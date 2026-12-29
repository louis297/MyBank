using System.Net;
using System.Text.Json.Nodes;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R21: the operator routes of account postings, in the operator frame. Ana is the operator.</summary>
public sealed class PostingRouteTests : OperatorRouteFixture
{
    private const string Credits = "/operator/core/credits";
    private const string Debits = "/operator/core/debits";
    private const string Transfers = "/operator/core/transfers";
    private const string Reversals = "/operator/core/reversals";
    private const string Accounts = "/operator/core/accounts";

    [Test]
    public async Task A_credit_and_a_debit_are_posted_once_in_the_name_of_the_operator()
    {
        await OnTheSharedDatabase();
        await Start();
        var (cash, account) = (await Cash(), await NewAccount());

        foreach (var (path, side, held) in new[] { (Credits, Side.Credit, 500m), (Debits, Side.Debit, 0m) })
        {
            var body = OfAnAccount(account, cash, "500.00");

            var answer = await Program.Post(path, body.ToJsonString());

            var posting = await PostingOf(body);
            Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, Made("posted", posting))));
            Assert.That((posting.AskedBy, posting.Narrative), Is.EqualTo(("ana", Narrative.Of("At the counter"))), path);
            Assert.That(posting.Lines.Single(line => line.Account is not null).Side, Is.EqualTo(side), path);
            Assert.That(posting.Lines.Single(line => line.Account is null), Is.EqualTo(PostingLine.Of(cash, side.Other(), NzdOf(500m))), path);
            await Answers(Program.Post(path, body.ToJsonString()), Made("alreadyPosted", posting));
            Assert.That((await BalanceRow(account))?.Kept, Is.EqualTo(NzdOf(held)), path);

            body["amount"]!["amount"] = "499.00";
            await Answers(Program.Post(path, body.ToJsonString()), $$"""{"outcome":"refused","reasonKind":"bookkeeping","reason":"referenceUsed","postingId":"{{posting.Id}}"}""");
        }
    }

    [Test]
    public async Task An_account_that_is_unused_since_a_later_date_is_named_with_that_date()
    {
        await ACore();
        await Start();
        var account = await AccountWith(100m);
        await WriteBalance(account, "UnusedSince = '2027-03-05'");

        foreach (var path in new[] { Credits, Debits })
        {
            await Answers(
                Program.Post(path, OfAnAccount(account, Cash1, "1.00").ToJsonString()),
                $$"""{"outcome":"refused","reasonKind":"business","reason":"unusedSinceLaterDate","accountNumber":"{{account}}","unusedSinceDate":"2027-03-05"}""");
        }
    }

    [Test]
    public async Task A_credit_or_a_debit_that_cannot_be_is_refused_with_the_kind_of_its_reason()
    {
        await OnTheSharedDatabase();
        await Start();
        var (cash, dollars, deposits) = (await Cash(), await Cash(Usd), await Deposits());
        var account = await NewAccount(deposits);
        var nobodys = AccountNumber.Of($"{account.Value[..^3]}001");

        foreach (var (path, place) in new[] { (Credits, 1), (Debits, 2) })
        {
            await Refuses(OfAnAccount(nobodys, cash), $"\"business\",\"reason\":\"unknownAccount\",\"accountNumber\":\"{nobodys}\"");
            await Refuses(OfAnAccount(account, cash, currency: "USD"), $"\"business\",\"reason\":\"wrongCurrency\",\"accountNumber\":\"{account}\",\"currency\":\"NZD\"");

            // What an account holds is looked at before the other side is, so the debits are of money that is there.
            await Posted(Credit(account, NzdOf(100m), cash));
            await Refuses(OfAnAccount(account, GlAccountNumber.Of("NO-SUCH")), $"\"bookkeeping\",\"reason\":\"unknownGlAccount\",\"line\":{place},\"glAccountNumber\":\"NO-SUCH\"");
            await Refuses(OfAnAccount(account, dollars), $"\"bookkeeping\",\"reason\":\"wrongCurrency\",\"line\":{place},\"currency\":\"USD\"");
            await Refuses(OfAnAccount(account, deposits), $"\"bookkeeping\",\"reason\":\"missingAccount\",\"line\":{place}");

            Task Refuses(JsonObject body, string reason) => IsRefused(path, body, reason);
        }

        await IsRefused(Debits, OfAnAccount(account, cash, "200.01"), "\"business\",\"reason\":\"insufficientFunds\",\"availableBalance\":{\"amount\":\"200.00\",\"currency\":\"NZD\"}");
    }

    [Test]
    public async Task A_transfer_is_posted_once_and_one_that_cannot_be_is_refused()
    {
        await OnTheSharedDatabase();
        await Start();
        var (from, to, dollars) = (await AccountWith(NzdOf(300m)), await NewAccount(), await NewAccount(currency: Usd));
        var nobodys = AccountNumber.Of($"{from.Value[..^3]}001");
        var body = Between(from, to, "200.00");

        var answer = await Program.Post(Transfers, body.ToJsonString());

        var posting = await PostingOf(body);
        Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, Made("posted", posting))));
        Assert.That((posting.AskedBy, posting.Narrative), Is.EqualTo(("ana", Narrative.Of("Rent"))));
        Assert.That(posting.Lines.Select(line => (line.Side, line.Account)), Is.EqualTo(new[] { (Side.Debit, await IdOf(from)), (Side.Credit, await IdOf(to)) }));
        await Answers(Program.Post(Transfers, body.ToJsonString()), Made("alreadyPosted", posting));

        await IsRefused(Transfers, Between(from, nobodys), $"\"business\",\"reason\":\"unknownAccount\",\"accountNumber\":\"{nobodys}\"");
        await IsRefused(Transfers, Between(from, from), "\"business\",\"reason\":\"sameAccount\"");
        await IsRefused(Transfers, Between(from, dollars), $"\"business\",\"reason\":\"wrongCurrency\",\"accountNumber\":\"{dollars}\",\"currency\":\"USD\"");
        await IsRefused(Transfers, Between(from, to, "100.01"), "\"business\",\"reason\":\"insufficientFunds\",\"availableBalance\":{\"amount\":\"100.00\",\"currency\":\"NZD\"}");
        body["narrative"] = "Bond";
        await Answers(Program.Post(Transfers, body.ToJsonString()), Made("alreadyPosted", posting));
        body["amount"]!["amount"] = "199.00";
        await Answers(
            Program.Post(Transfers, body.ToJsonString()), $$"""{"outcome":"refused","reasonKind":"bookkeeping","reason":"referenceUsed","postingId":"{{posting.Id}}"}""");
        Assert.That((await BalanceRow(from), await BalanceRow(to)), Is.EqualTo((Holds(NzdOf(100m), 2), Holds(NzdOf(200m), 1))));
    }

    /// <summary>What is put in the place of a field, as JSON, or null for a field that is left out; and the field that the answer names.</summary>
    private static IEnumerable<TestCaseData> OutsideItsForm()
    {
        (string Field, string? Value, string Named)[] everywhere =
        [
            ("postingReference", "\"PAY-1\"", "postingReference"),
            ("postingReference", $"\"OP-{new string('1', 33)}\"", "postingReference"),
            ("postingReference", "\"OP-\"", "postingReference"),
            ("amount", null, "amount"),
            ("amount", "\"1.00\"", "amount"),
            ("amount", """{ "amount": "0.00", "currency": "NZD" }""", "amount.amount"),
            ("amount", """{ "amount": "-1.00", "currency": "NZD" }""", "amount.amount"),
            ("amount", """{ "amount": "1.005", "currency": "NZD" }""", "amount.amount"),
            ("amount", """{ "amount": 1, "currency": "NZD" }""", "amount.amount"),
            ("amount", """{ "currency": "NZD" }""", "amount.amount"),
            ("amount", """{ "amount": "1.00" }""", "amount.currency"),
            ("amount", """{ "amount": "1.00", "currency": "nzd" }""", "amount.currency"),
            ("amount", """{ "amount": "1.00", "currency": "NZD", "side": "debit" }""", "amount.side"),
            ("narrative", $"\"{new string('a', 141)}\"", "narrative"),
            ("valueDate", "\"2030-1-1\"", "valueDate"),
            ("valueDate", "\"2030-02-30\"", "valueDate"),
            ("bookingDate", "\"2030-01-01\"", "bookingDate"),
        ];
        (string Field, string? Value, string Named)[] ofAnAccount =
        [
            ("accountNumber", "\"99-0001-0500008-000\"", "accountNumber"),
            ("accountNumber", null, "accountNumber"),
            ("glAccountNumber", "\"cash\"", "glAccountNumber"),
            ("glAccountNumber", null, "glAccountNumber"),
        ];
        (string Field, string? Value, string Named)[] ofATransfer =
        [
            ("fromAccountNumber", "\"99-0001-0500008-000\"", "fromAccountNumber"),
            ("toAccountNumber", "\"99-0001-0500008-000\"", "toAccountNumber"),
            ("toAccountNumber", null, "toAccountNumber"),
            ("glAccountNumber", "\"1010-NZD\"", "glAccountNumber"),
        ];
        return new[] { (Credits, Of: ofAnAccount), (Debits, Of: ofAnAccount), (Transfers, Of: ofATransfer) }
            .SelectMany(route => everywhere.Concat(route.Of).Select(its => new TestCaseData(route.Item1, its.Field, its.Value, its.Named)));
    }

    [TestCaseSource(nameof(OutsideItsForm))]
    public async Task A_request_to_post_that_is_outside_its_form_answers_400_and_writes_nothing(string path, string field, string? value, string named)
    {
        await OnTheSharedDatabase();
        await Start();
        var (account, another) = (await NewAccount(), await NewAccount());
        var body = path == Transfers ? Between(account, another) : OfAnAccount(account, await Cash());
        var reference = ReferenceOf(body);
        body.Remove(field);
        if (value is not null)
        {
            body[field] = JsonNode.Parse(value);
        }

        AssertInvalid(await Program.Post(path, body.ToJsonString()), named);

        Assert.That(await Postings.Read(reference, CancellationToken.None), Is.Null);
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 0)));
    }

    [Test]
    public async Task The_lines_of_an_account_are_read_after_a_line_number_with_its_balance()
    {
        await InFastForward();
        await Start();
        var (cash, account, another) = (await Cash(), await NewAccount(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(500m), cash, narrative: "Paid in"));
        var transfer = await Posted(Transfer(account, another, NzdOf(500m)));
        var reversal = await Posted(Reverse(credit.Id));
        string[] lines =
        [
            Line(1, "credit", credit, ",\"narrative\":\"Paid in\""), Line(2, "debit", transfer, ""), Line(3, "debit", reversal, $",\"reversesPostingId\":\"{credit.Id}\""),
        ];

        await Answers(Program.Get($"{Accounts}/{account}/lines/0"), With(string.Join(',', lines)));
        await Answers(Program.Get($"{Accounts}/{account}/lines/2"), With(lines[2]));
        await Answers(Program.Get($"{Accounts}/{account}/lines/3"), With(string.Empty));
        await Answers(Program.Get($"{Accounts}/{account.Value[..^3]}001/lines/0"), """{"outcome":"unknownAccount"}""");
        Assert.That(
            (await Program.Get($"{Accounts}/{account}")).Body,
            Does.EndWith(""","balance":{"amount":"-500.00","currency":"NZD"},"amountOnHold":{"amount":"0.00","currency":"NZD"},"availableBalance":{"amount":"-500.00","currency":"NZD"},"lastLineNumber":3}"""));

        foreach (var after in new[] { "-1", "01", "abc", "99999999999999999999" })
        {
            AssertInvalid(await Program.Get($"{Accounts}/{account}/lines/{after}"), "afterLineNumber");
        }

        AssertInvalid(await Program.Get($"{Accounts}/99-0001-0500008-000/lines/0"), "accountNumber");
        AssertError(await Program.Get($"{Accounts}/{account}/lines/0?limit=5"), HttpStatusCode.BadRequest, "invalidRequest");

        string With(string its) =>
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","currency":"NZD","balance":{"amount":"-500.00","currency":"NZD"},"availableBalance":{"amount":"-500.00","currency":"NZD"},"lastLineNumber":3,"lines":[{{{its}}}]}""";
        static string Line(int number, string side, Posting posting, string more) =>
            $$$"""{"lineNumber":{{{number}}},"side":"{{{side}}}","amount":{"amount":"500.00","currency":"NZD"},"postingId":"{{{posting.Id}}}","postingReference":"{{{posting.Reference}}}","postingKind":"movement","bookingDate":"2027-03-01","valueDate":"2027-03-01","recordedDateTime":"2027-03-01T02:00:00Z"{{{more}}}}""";
    }

    [Test]
    public void The_table_of_Core_Accounts_holds_twenty_routes_and_none_that_changes_a_state()
    {
        Assert.That(OperatorRoutes.Table, Has.Count.EqualTo(20));
        Assert.That(
            OperatorRoutes.Table.Select(route => $"{route.Method} {route.Path}"),
            Is.SupersetOf(new[]
            {
                $"POST {Credits}",
                $"POST {Debits}",
                $"POST {Transfers}",
                $"POST {Reversals}",
                $"GET {Accounts}/{{accountNumber}}/lines/{{afterLineNumber}}",
                $"GET {Accounts}/{{accountNumber}}/balances/{{valueDate}}",
                $"GET {Accounts}/{{accountNumber}}/balances/{{valueDate}}/closed-business-dates/{{businessDate}}",
                "GET /operator/core/subledger-comparison",
                "POST /operator/core/proof-runs",
                "GET /operator/core/proof-runs/{afterProofRunId}",
                "POST /operator/core/holds",
                "POST /operator/core/released-holds",
                $"GET {Accounts}/{{accountNumber}}/holds",
                "POST /operator/core/account-freezes",
                "POST /operator/core/lifted-account-freezes",
                $"GET {Accounts}/{{accountNumber}}/state-changes/{{afterAccountStateChangeId}}",
            }));
        Assert.That(OperatorRoutes.Table.Select(route => route.Path), Has.None.EqualTo("/operator/core/account-state-changes"), "the route of Core.Interest, which looks at the accrued interest first (PE2 R33)");
    }

    [Test]
    public async Task A_posting_is_reversed_once_whether_or_not_it_names_an_account()
    {
        await InFastForward();
        await Start();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        var glPosting = await GlPosting(await Cash(), cash, NzdOf(5m));
        await OnDay(2);

        foreach (var (posting, reference) in new[] { (credit, "OP-undo-1"), (glPosting, "OP-undo-2") })
        {
            var answer = await Program.Post(Reversals, Undo(reference, posting.Id.ToString(), "Booked wrongly"));

            var reversal = (await Postings.Read(PostingReference.Of(reference), CancellationToken.None))!;
            Assert.That((reversal.Reverses, reversal.AskedBy, reversal.Narrative), Is.EqualTo((posting.Id, "ana", Narrative.Of("Booked wrongly"))));
            Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"posted","postingId":"{{reversal.Id}}","bookingDate":"2027-03-02","valueDate":"2027-03-01"}""")));
            await Answers(
                Program.Post(Reversals, Undo(reference, posting.Id.ToString())),
                $$"""{"outcome":"alreadyPosted","postingId":"{{reversal.Id}}","bookingDate":"2027-03-02","valueDate":"2027-03-01"}""");

            await Refuses("OP-again", posting.Id.ToString(), $"\"alreadyReversed\",\"reversedByPostingId\":\"{reversal.Id}\"");
            await Refuses("OP-again", reversal.Id.ToString(), "\"isAReversal\"");
            await Refuses(reference, reversal.Id.ToString(), $"\"referenceUsed\",\"postingId\":\"{reversal.Id}\"");
        }

        foreach (var (kind, word) in new[] { (PostingKind.Interest, "interest"), (PostingKind.Accrual, "accrual"), (PostingKind.Tax, "tax") })
        {
            var its = await OfTheBanksOwn(kind, account);
            await Answers(
                Program.Post(Reversals, Undo("OP-again", its.Id.ToString())), $$"""{"outcome":"refused","reasonKind":"business","reason":"notAMovement","postingKind":"{{word}}"}""");
        }

        await Refuses("OP-again", "999999", "\"unknownPosting\"");
        Assert.That(await Postings.Read(PostingReference.Of("OP-again"), CancellationToken.None), Is.Null);

        Task Refuses(string reference, string posting, string reason) =>
            Answers(Program.Post(Reversals, Undo(reference, posting)), $$$"""{"outcome":"refused","reasonKind":"bookkeeping","reason":{{{reason}}}}""");
    }

    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "017" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "-1" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "0" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": 17 }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "99999999999999999999" }""", "reversesPostingId")]
    [TestCase("""{ "postingReference": "1", "reversesPostingId": "17" }""", "postingReference")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "17", "narrative": "" }""", "narrative")]
    [TestCase("""{ "postingReference": "OP-1", "reversesPostingId": "17", "valueDate": "2030-01-01" }""", "valueDate")]
    public async Task A_reversal_outside_its_form_answers_400(string body, string named)
    {
        await OnTheSharedDatabase();
        await Start();

        AssertInvalid(await Program.Post(Reversals, body), named);
    }

    [Test]
    public async Task With_no_business_date_each_change_is_to_be_tried_again_later_and_a_read_is_answered()
    {
        await Empty();
        await Start();

        foreach (var (path, body) in Changes())
        {
            AssertError(await Program.Post(path, body), HttpStatusCode.ServiceUnavailable, "unavailable");
        }

        await Answers(Program.Get(SomeLines), """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await OnTheSharedDatabase();
        await Start();
        WithNoGoodCredential();

        var statuses = new List<HttpStatusCode>();
        foreach (var (path, body) in Changes())
        {
            statuses.Add((await Program.Post(path, body)).Status);
        }

        statuses.Add((await Program.Get(SomeLines)).Status);
        Assert.That(statuses, Has.Count.EqualTo(5).And.All.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Postings.Read(PostingReference.Of("OP-good"), CancellationToken.None), Is.Null);
    }

    private const string SomeLines = $"{Accounts}/99-0001-0500007-000/lines/0";

    /// <summary>One good request for each route that changes something.</summary>
    private static (string Path, string Body)[] Changes()
    {
        var (one, another, cash) = (AccountNumber.Of("99-0001-0500007-000"), AccountNumber.Of("99-0001-0500023-000"), GlAccountNumber.Of("1010-NZD"));
        return
        [
            (Credits, OfAnAccount(one, cash, reference: "OP-good").ToJsonString()),
            (Debits, OfAnAccount(one, cash, reference: "OP-good").ToJsonString()),
            (Transfers, Between(one, another, reference: "OP-good").ToJsonString()),
            (Reversals, Undo("OP-good", "17")),
        ];
    }

    /// <summary>The body of a credit or a debit, under a new reference unless one is given.</summary>
    private static JsonObject OfAnAccount(AccountNumber account, GlAccountNumber otherSide, string amount = "1.00", string currency = "NZD", string? reference = null) => new()
    {
        ["postingReference"] = reference ?? NewOperatorReference(),
        ["accountNumber"] = account.Value,
        ["amount"] = new JsonObject { ["amount"] = amount, ["currency"] = currency },
        ["glAccountNumber"] = otherSide.Value,
        ["narrative"] = "At the counter",
    };

    /// <summary>The body of a transfer, under a new reference unless one is given.</summary>
    private static JsonObject Between(AccountNumber from, AccountNumber to, string amount = "1.00", string? reference = null) => new()
    {
        ["postingReference"] = reference ?? NewOperatorReference(),
        ["fromAccountNumber"] = from.Value,
        ["toAccountNumber"] = to.Value,
        ["amount"] = new JsonObject { ["amount"] = amount, ["currency"] = "NZD" },
        ["narrative"] = "Rent",
    };

    private static string Undo(string reference, string posting, string? narrative = null) =>
        $$"""{ "postingReference": "{{reference}}", "reversesPostingId": "{{posting}}"{{(narrative is null ? string.Empty : $", \"narrative\": \"{narrative}\"")}} }""";

    private static PostingReference ReferenceOf(JsonObject body) => PostingReference.Of(body["postingReference"]!.GetValue<string>());

    /// <summary>The posting that holds the reference of a request. It fails when there is none.</summary>
    private async Task<Posting> PostingOf(JsonObject body)
    {
        var posting = await Postings.Read(ReferenceOf(body), CancellationToken.None);
        Assert.That(posting, Is.Not.Null, "nothing was posted");
        return posting!;
    }

    private static string Made(string outcome, Posting posting) =>
        $$"""{"outcome":"{{outcome}}","postingId":"{{posting.Id}}","bookingDate":"{{posting.BookingDate}}","valueDate":"{{posting.ValueDate}}"}""";

    /// <summary>Holds that a request is refused, and that nothing was posted under its reference.</summary>
    private async Task IsRefused(string path, JsonObject body, string reason)
    {
        await Answers(Program.Post(path, body.ToJsonString()), $$$"""{"outcome":"refused","reasonKind":{{{reason}}}}""");
        Assert.That(await Postings.Read(ReferenceOf(body), CancellationToken.None), Is.Null);
    }
}
