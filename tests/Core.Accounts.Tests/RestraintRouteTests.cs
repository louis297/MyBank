using System.Net;
using System.Text.Json.Nodes;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R22: the operator routes of holds, account freezes and account states, in the operator frame. Ana is the operator.</summary>
public sealed class RestraintRouteTests : OperatorRouteFixture
{
    private const string PlacedHolds = "/operator/core/holds";
    private const string ReleasedHolds = "/operator/core/released-holds";
    private const string AccountFreezes = "/operator/core/account-freezes";
    private const string LiftedFreezes = "/operator/core/lifted-account-freezes";
    private const string StateChanges = "/operator/core/account-state-changes";
    private const string Accounts = "/operator/core/accounts";
    private const string SomeAccount = "99-0001-0500007-000";

    [Test]
    public async Task A_hold_is_placed_and_released_once_in_the_name_of_the_operator()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await AccountWith(NzdOf(500m));
        var body = OfAHold(account, "120.00");

        var answer = await Program.Post(PlacedHolds, body.ToJsonString());

        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        var hold = (await Holds(account)).Single();
        var id = HoldId.Of(hold.HoldId);
        Assert.That(answer.Body, Is.EqualTo($$"""{"outcome":"placed","holdId":"{{id}}"}"""));
        Assert.That((hold.Amount, hold.Reason, hold.PlacedBy), Is.EqualTo((NzdOf(120m), "Cheque 000117 under inquiry", "ana")));
        await Answers(Program.Post(PlacedHolds, body.ToJsonString()), $$"""{"outcome":"alreadyPlaced","holdId":"{{id}}"}""");
        body["amount"]!["amount"] = "130.00";
        AssertError(await Program.Post(PlacedHolds, body.ToJsonString()), HttpStatusCode.Conflict, "requestIdReused");

        await Answers(Program.Post(ReleasedHolds, Ended("holdId", id.ToString())), $$"""{"outcome":"released","holdId":"{{id}}"}""");
        await Answers(Program.Post(ReleasedHolds, Ended("holdId", id.ToString(), "Another reason")), $$"""{"outcome":"alreadyReleased","holdId":"{{id}}"}""");
        await Answers(Program.Post(ReleasedHolds, Ended("holdId", "9223372036854775807")), """{"outcome":"unknownHold"}""");
        var release = (await ReleaseOf(id))!;
        Assert.That((release.Reason, release.ReleasedBy), Is.EqualTo(("It is over", "ana")));
    }

    [Test]
    public async Task A_hold_that_cannot_be_is_refused_with_what_was_found()
    {
        await OnTheSharedDatabase();
        await Start();
        var (account, dormant, closed) = (await AccountWithHold(500m, 120m), await AccountWith(NzdOf(1m)), await NewAccount());
        var nobodys = Nobodys(account);
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(closed, AccountState.Closed));

        await Refuses(OfAHold(nobodys), $"\"unknownAccount\",\"accountNumber\":\"{nobodys}\"");
        await Refuses(OfAHold(account, currency: "USD"), $"\"wrongCurrency\",\"accountNumber\":\"{account}\",\"currency\":\"NZD\"");
        await Refuses(OfAHold(closed), $"\"accountClosed\",\"accountNumber\":\"{closed}\"");
        await Refuses(OfAHold(dormant), $"\"accountDormant\",\"accountNumber\":\"{dormant}\"");
        await Refuses(OfAHold(account, "380.01"), "\"insufficientFunds\",\"availableBalance\":{\"amount\":\"380.00\",\"currency\":\"NZD\"}");
        var freeze = await Placed(PlaceFreeze(account));
        await Refuses(OfAHold(account), $"\"accountFrozen\",\"accountNumber\":\"{account}\",\"accountFreezeId\":\"{freeze}\",\"blocks\":\"debits\"");

        Task Refuses(JsonObject body, string reason) => IsRefused(PlacedHolds, body, reason);
    }

    [Test]
    public async Task An_account_is_frozen_and_the_freeze_is_lifted_once_in_the_name_of_the_operator()
    {
        await OnTheSharedDatabase();
        await Start();
        var (account, closed) = (await NewAccount(), await NewAccount());
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(closed, AccountState.Closed));
        var body = OfAFreeze(account);

        var answer = await Program.Post(AccountFreezes, body.ToJsonString());

        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        var freeze = (await Freezes(account)).Single();
        var id = AccountFreezeId.Of(freeze.AccountFreezeId);
        Assert.That(answer.Body, Is.EqualTo($$"""{"outcome":"placed","accountFreezeId":"{{id}}"}"""));
        Assert.That((freeze.Blocks, freeze.Reason, freeze.PlacedBy), Is.EqualTo((FreezeBlocks.Debits, "Order of the District Court", "ana")));
        await Answers(Program.Post(AccountFreezes, body.ToJsonString()), $$"""{"outcome":"alreadyPlaced","accountFreezeId":"{{id}}"}""");
        body["blocks"] = "allActivity";
        AssertError(await Program.Post(AccountFreezes, body.ToJsonString()), HttpStatusCode.Conflict, "requestIdReused");

        await IsRefused(AccountFreezes, OfAFreeze(account, "allActivity"), $"\"alreadyFrozen\",\"accountFreezeId\":\"{id}\",\"blocks\":\"debits\"");
        await IsRefused(AccountFreezes, OfAFreeze(closed), $"\"accountClosed\",\"accountNumber\":\"{closed}\"");
        await IsRefused(AccountFreezes, OfAFreeze(Nobodys(account)), $"\"unknownAccount\",\"accountNumber\":\"{Nobodys(account)}\"");

        await Answers(Program.Post(LiftedFreezes, Ended("accountFreezeId", id.ToString())), $$"""{"outcome":"lifted","accountFreezeId":"{{id}}"}""");
        await Answers(Program.Post(LiftedFreezes, Ended("accountFreezeId", id.ToString(), "Another reason")), $$"""{"outcome":"alreadyLifted","accountFreezeId":"{{id}}"}""");
        await Answers(Program.Post(LiftedFreezes, Ended("accountFreezeId", "9223372036854775807")), """{"outcome":"unknownAccountFreeze"}""");
        var lifting = (await LiftingOf(id))!;
        Assert.That((lifting.Reason, lifting.LiftedBy), Is.EqualTo(("It is over", "ana")));
    }

    [Test]
    public async Task The_state_of_an_account_is_changed_once_in_the_name_of_the_operator()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await NewAccount();
        var body = OfAChange(account, "dormant");

        await Answers(Program.Post(StateChanges, body.ToJsonString()), """{"outcome":"changed","fromAccountState":"open","accountState":"dormant"}""");

        var change = (await Changes(account)).Single();
        Assert.That((change.Reason, change.ChangedBy), Is.EqualTo(("At the customer's request", "ana")));
        await Answers(Program.Post(StateChanges, body.ToJsonString()), """{"outcome":"alreadyChanged","fromAccountState":"open","accountState":"dormant"}""");
        body["accountState"] = "closed";
        AssertError(await Program.Post(StateChanges, body.ToJsonString()), HttpStatusCode.Conflict, "requestIdReused");

        await IsRefused(StateChanges, OfAChange(account, "dormant"), "\"sameState\",\"accountState\":\"dormant\"");
        await Answers(Program.Post(StateChanges, OfAChange(account, "closed").ToJsonString()), """{"outcome":"changed","fromAccountState":"dormant","accountState":"closed"}""");
        await IsRefused(StateChanges, OfAChange(account, "open"), $"\"accountClosed\",\"accountNumber\":\"{account}\"");
        await IsRefused(StateChanges, OfAChange(Nobodys(account), "closed"), $"\"unknownAccount\",\"accountNumber\":\"{Nobodys(account)}\"");
    }

    [Test]
    public async Task A_closing_that_cannot_be_is_refused_with_what_stands_in_its_way()
    {
        await OnTheSharedDatabase();
        await Start();
        var (held, below) = (await AccountWithHold(100m, 40m), await AccountBelowZero(80m));

        await IsRefused(StateChanges, OfAChange(held, "closed"), "\"holdsInPlace\",\"amountOnHold\":{\"amount\":\"40.00\",\"currency\":\"NZD\"}");
        await IsRefused(StateChanges, OfAChange(below, "closed"), "\"balanceNotZero\",\"balance\":{\"amount\":\"-80.00\",\"currency\":\"NZD\"}");
        var freeze = await Placed(PlaceFreeze(held, FreezeBlocks.AllActivity));
        await IsRefused(
            StateChanges, OfAChange(held, "closed"), $"\"accountFrozen\",\"accountNumber\":\"{held}\",\"accountFreezeId\":\"{freeze}\",\"blocks\":\"allActivity\"");
    }

    /// <summary>A route, what is put in the place of a field, as JSON, or null for a field that is left out; and the field that the answer names.</summary>
    private static IEnumerable<(string Path, string Field, string? Value, string Named)> OutsideItsForm()
    {
        var tooLong = $"\"{new string('a', 141)}\"";
        foreach (var path in new[] { PlacedHolds, ReleasedHolds, AccountFreezes, LiftedFreezes, StateChanges })
        {
            foreach (var reason in new[] { null, tooLong, "\"\"", "\"two\\nlines\"" })
            {
                yield return (path, "reason", reason, "reason");
            }

            yield return (path, "narrative", "\"Rent\"", "narrative");
        }

        foreach (var path in new[] { PlacedHolds, AccountFreezes, StateChanges })
        {
            yield return (path, "requestId", null, "requestId");
            yield return (path, "requestId", $"\"{new string('1', 36)}\"", "requestId");
            yield return (path, "accountNumber", "\"99-0001-0500008-000\"", "accountNumber");
        }

        foreach (var (path, field) in new[] { (ReleasedHolds, "holdId"), (LiftedFreezes, "accountFreezeId") })
        {
            yield return (path, "requestId", "\"1\"", "requestId");
            foreach (var id in new[] { null, "\"017\"", "\"-1\"", "\"0\"", "17" })
            {
                yield return (path, field, id, field);
            }
        }

        foreach (var amount in new[] { "\"0.00\"", "\"-1.00\"", "\"1.005\"", "1" })
        {
            yield return (PlacedHolds, "amount", $"{{\"amount\":{amount},\"currency\":\"NZD\"}}", "amount.amount");
        }

        yield return (AccountFreezes, "blocks", "\"credits\"", "blocks");
        yield return (AccountFreezes, "blocks", "\"Debits\"", "blocks");
        yield return (StateChanges, "accountState", "\"frozen\"", "accountState");
        yield return (StateChanges, "accountState", "\"Closed\"", "accountState");
    }

    [Test]
    public async Task A_request_outside_its_form_answers_400_and_writes_nothing()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await AccountWithHold(100m, 10m);
        var before = await BalanceRow(account);

        foreach (var (path, field, value, named) in OutsideItsForm())
        {
            var body = Good(account).Single(good => good.Path == path).Body;
            body.Remove(field);
            if (value is not null)
            {
                body[field] = JsonNode.Parse(value);
            }

            AssertInvalid(await Program.Post(path, body.ToJsonString()), named);
        }

        foreach (var (path, _) in Good(account))
        {
            AssertError(await Program.Post(path, "null"), HttpStatusCode.BadRequest, "invalidRequest");
        }

        Assert.That(((await Holds(account)).Count, (await Freezes(account)).Count, (await Changes(account)).Count), Is.EqualTo((1, 0, 0)));
        Assert.That(await BalanceRow(account), Is.EqualTo(before));
    }

    [Test]
    public async Task An_account_and_its_holds_are_read_as_they_are_now()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await AccountWith(NzdOf(500m));
        await Answers(Program.Get($"{Accounts}/{account}/holds"), OfTheHolds("500.00", "0.00", "500.00", string.Empty));

        var (first, second) = (await Placed(PlaceHold(account, NzdOf(120m), reason: "Cheque 000117")), await Placed(PlaceHold(account, NzdOf(30m))));
        await Released(ReleaseHold(await Placed(PlaceHold(account, NzdOf(1m)))));
        var freeze = await Placed(PlaceFreeze(account, reason: "Order of a court"));

        await Answers(
            Program.Get($"{Accounts}/{account}/holds"), OfTheHolds("500.00", "150.00", "350.00", $"{Hold(first, "120.00", "Cheque 000117")},{Hold(second, "30.00", "Test hold")}"));
        var read = await Program.Get($"{Accounts}/{account}");
        Assert.That(read.Body, Does.Contain("\"accountState\":\"open\"").And.EndsWith(
            $$$""","balance":{"amount":"500.00","currency":"NZD"},"amountOnHold":{"amount":"150.00","currency":"NZD"},"availableBalance":{"amount":"350.00","currency":"NZD"},"lastLineNumber":1,"accountFreeze":{"accountFreezeId":"{{{freeze}}}","blocks":"debits","reason":"Order of a court","placedDate":"2030-01-01","placedBy":"local","placedDateTime":"2027-03-01T02:00:00Z"}}"""));

        await Answers(Program.Get($"{Accounts}/{Nobodys(account)}/holds"), """{"outcome":"unknownAccount"}""");
        AssertInvalid(await Program.Get($"{Accounts}/99-0001-0500008-000/holds"), "accountNumber");
        AssertError(await Program.Get($"{Accounts}/{account}/holds?released=true"), HttpStatusCode.BadRequest, "invalidRequest");

        string OfTheHolds(string balance, string onHold, string available, string holds) =>
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","currency":"NZD","balance":{"amount":"{{{balance}}}","currency":"NZD"},"amountOnHold":{"amount":"{{{onHold}}}","currency":"NZD"},"availableBalance":{"amount":"{{{available}}}","currency":"NZD"},"holds":[{{{holds}}}]}""";
        static string Hold(HoldId id, string amount, string reason) =>
            $$$"""{"holdId":"{{{id}}}","amount":{"amount":"{{{amount}}}","currency":"NZD"},"reason":"{{{reason}}}","placedDate":"2030-01-01","placedBy":"local","placedDateTime":"2027-03-01T02:00:00Z"}""";
    }

    [Test]
    public async Task A_posting_that_what_an_account_is_stands_in_the_way_of_is_refused_for_a_reason_of_the_banks_business()
    {
        await OnTheSharedDatabase();
        await Start();
        var (cash, open) = (await Cash(), await AccountWith(NzdOf(100m)));
        var (noDebits, frozen, dormant) = (await AccountWith(NzdOf(100m)), await AccountWith(NzdOf(100m)), await AccountWith(NzdOf(100m)));
        var (closed, credit) = await ClosedAccount(cash);
        var debits = $"\"accountFrozen\",\"accountNumber\":\"{noDebits}\",\"accountFreezeId\":\"{await Placed(PlaceFreeze(noDebits))}\",\"blocks\":\"debits\"";
        var allActivity =
            $"\"accountFrozen\",\"accountNumber\":\"{frozen}\",\"accountFreezeId\":\"{await Placed(PlaceFreeze(frozen, FreezeBlocks.AllActivity))}\",\"blocks\":\"allActivity\"";
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));

        await Refuses("debits", OfAPosting(noDebits), debits);
        await Refuses("debits", OfAPosting(dormant), $"\"accountDormant\",\"accountNumber\":\"{dormant}\"");
        await Refuses("debits", OfAPosting(closed), Closed());
        await Refuses("credits", OfAPosting(frozen), allActivity);
        await Refuses("credits", OfAPosting(closed), Closed());
        await Refuses("transfers", Between(noDebits, open), debits);
        await Refuses("transfers", Between(open, frozen), allActivity);
        await Refuses("transfers", Between(dormant, open), $"\"accountDormant\",\"accountNumber\":\"{dormant}\"");
        await Refuses("transfers", Between(open, closed), Closed());
        await Refuses("reversals", new JsonObject { ["postingReference"] = NewOperatorReference(), ["reversesPostingId"] = credit.Id.ToString() }, Closed());

        string Closed() => $"\"accountClosed\",\"accountNumber\":\"{closed}\"";
        Task Refuses(string route, JsonObject body, string reason) =>
            Answers(Program.Post($"/operator/core/{route}", body.ToJsonString()), $$$"""{"outcome":"refused","reasonKind":"business","reason":{{{reason}}}}""");
        JsonObject OfAPosting(AccountNumber account) => new()
        {
            ["postingReference"] = NewOperatorReference(), ["accountNumber"] = account.Value, ["amount"] = Nzd1(), ["glAccountNumber"] = cash.Value,
        };
        static JsonObject Between(AccountNumber from, AccountNumber to) => new()
        {
            ["postingReference"] = NewOperatorReference(), ["fromAccountNumber"] = from.Value, ["toAccountNumber"] = to.Value, ["amount"] = Nzd1(),
        };
        static JsonObject Nzd1() => new() { ["amount"] = "1.00", ["currency"] = "NZD" };
    }

    [Test]
    public async Task While_the_core_takes_no_business_a_release_and_a_lifting_are_to_be_tried_again_later()
    {
        await InFastForward();
        await Start();
        var account = await AccountWith(NzdOf(500m));
        var hold = await Placed(PlaceHold(account, NzdOf(120m)));
        var freeze = await Placed(PlaceFreeze(account));
        await StartAlone();

        AssertError(await Program.Post(ReleasedHolds, Ended("holdId", hold.ToString())), HttpStatusCode.ServiceUnavailable, "unavailable");
        AssertError(await Program.Post(LiftedFreezes, Ended("accountFreezeId", freeze.ToString())), HttpStatusCode.ServiceUnavailable, "unavailable");

        Assert.That(await ReleaseOf(hold), Is.Null);
        Assert.That(await LiftingOf(freeze), Is.Null);
        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 120m, 380m)));
    }

    [Test]
    public async Task With_no_business_date_each_change_is_to_be_tried_again_later_and_a_read_is_answered()
    {
        await Empty();
        await Start();

        foreach (var (path, body) in Good(AccountNumber.Of(SomeAccount)).Where(good => good.Path is PlacedHolds or AccountFreezes or StateChanges))
        {
            AssertError(await Program.Post(path, body.ToJsonString()), HttpStatusCode.ServiceUnavailable, "unavailable");
        }

        await Answers(Program.Post(ReleasedHolds, Ended("holdId", "1")), """{"outcome":"unknownHold"}""");
        await Answers(Program.Post(LiftedFreezes, Ended("accountFreezeId", "1")), """{"outcome":"unknownAccountFreeze"}""");
        await Answers(Program.Get($"{Accounts}/{SomeAccount}/holds"), """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await AccountWith(NzdOf(100m));
        WithNoGoodCredential();

        var statuses = new List<HttpStatusCode>();
        foreach (var (path, body) in Good(account))
        {
            statuses.Add((await Program.Post(path, body.ToJsonString())).Status);
        }

        statuses.Add((await Program.Get($"{Accounts}/{account}/holds")).Status);
        Assert.That(statuses, Has.Count.EqualTo(6).And.All.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1)));
    }

    private static AccountNumber Nobodys(AccountNumber account) => AccountNumber.Of($"{account.Value[..^3]}001");

    private Task IsRefused(string path, JsonObject body, string reason) => Answers(Program.Post(path, body.ToJsonString()), $$$"""{"outcome":"refused","reason":{{{reason}}}}""");

    /// <summary>One good request for each route that changes something.</summary>
    private static (string Path, JsonObject Body)[] Good(AccountNumber account) =>
    [
        (PlacedHolds, OfAHold(account)),
        (ReleasedHolds, new JsonObject { ["holdId"] = "17", ["reason"] = "It is over" }),
        (AccountFreezes, OfAFreeze(account)),
        (LiftedFreezes, new JsonObject { ["accountFreezeId"] = "17", ["reason"] = "It is over" }),
        (StateChanges, OfAChange(account, "dormant")),
    ];

    private static JsonObject OfAHold(AccountNumber account, string amount = "1.00", string currency = "NZD") => new()
    {
        ["requestId"] = NewRequest().Value,
        ["accountNumber"] = account.Value,
        ["amount"] = new JsonObject { ["amount"] = amount, ["currency"] = currency },
        ["reason"] = "Cheque 000117 under inquiry",
    };

    private static JsonObject OfAFreeze(AccountNumber account, string blocks = "debits") => new()
    {
        ["requestId"] = NewRequest().Value, ["accountNumber"] = account.Value, ["blocks"] = blocks, ["reason"] = "Order of the District Court",
    };

    private static JsonObject OfAChange(AccountNumber account, string state) => new()
    {
        ["requestId"] = NewRequest().Value, ["accountNumber"] = account.Value, ["accountState"] = state, ["reason"] = "At the customer's request",
    };

    /// <summary>The body of the release of a hold, or of the lifting of an account freeze.</summary>
    private static string Ended(string field, string id, string reason = "It is over") => new JsonObject { [field] = id, ["reason"] = reason }.ToJsonString();
}
