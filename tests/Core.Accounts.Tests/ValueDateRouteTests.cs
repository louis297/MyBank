using System.Net;
using System.Text.Json.Nodes;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL4 R14: the field valueDate, and the routes of the balance of an account on a value date, in the operator frame. Ana is the operator.</summary>
public sealed class ValueDateRouteTests : OperatorRouteFixture
{
    private const string Credits = "/operator/core/credits";
    private const string Accounts = "/operator/core/accounts";

    [TestCase(Credits)]
    [TestCase("/operator/core/debits")]
    [TestCase("/operator/core/transfers")]
    public async Task A_value_date_may_be_given_and_is_refused_after_the_business_date_and_before_the_opening(string path)
    {
        await OnTheSharedDatabase();
        await Start();
        var (cash, account, another) = (await Cash(), await AccountWith(NzdOf(100m)), await NewAccount());
        JsonObject Body(string reference, string valueDate) =>
            path.EndsWith("transfers", StringComparison.Ordinal) ? Transfer(reference, account, another, valueDate) : OfAnAccount(reference, account, cash, valueDate);

        var (posted, refused) = (NewOperatorReference(), NewOperatorReference());
        var answer = await Program.Post(path, Body(posted, "2030-01-01").ToJsonString());
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        var posting = (await Postings.Read(PostingReference.Of(posted), CancellationToken.None))!;
        Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"posted","postingId":"{{posting.Id}}","bookingDate":"2030-01-01","valueDate":"2030-01-01"}""")));

        await Answers(
            Program.Post(path, Body(refused, "2030-01-02").ToJsonString()),
            """{"outcome":"refused","reasonKind":"bookkeeping","reason":"valueDateAfterBusinessDate","businessDate":"2030-01-01"}""");
        await Answers(
            Program.Post(path, Body(refused, "2029-12-31").ToJsonString()),
            $$"""{"outcome":"refused","reasonKind":"business","reason":"valueDateBeforeOpening","accountNumber":"{{account}}","openedDate":"2030-01-01"}""");
        Assert.That(await Postings.Read(PostingReference.Of(refused), CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task A_back_dated_credit_is_posted_once_and_its_reversal_has_its_value_date()
    {
        await InFastForward();
        await Start();
        var (cash, account) = (await Cash(), await NewAccount());
        await OnDay(4);
        var body = OfAnAccount("OP-back-1", account, cash, "2027-03-02");

        var answer = await Program.Post(Credits, body.ToJsonString());

        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        var credit = (await Postings.Read(PostingReference.Of("OP-back-1"), CancellationToken.None))!;
        Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"posted","postingId":"{{credit.Id}}","bookingDate":"2027-03-04","valueDate":"2027-03-02"}""")));
        await Answers(Program.Post(Credits, body.ToJsonString()), $$"""{"outcome":"alreadyPosted","postingId":"{{credit.Id}}","bookingDate":"2027-03-04","valueDate":"2027-03-02"}""");
        body.Remove("valueDate");
        await Answers(Program.Post(Credits, body.ToJsonString()), $$"""{"outcome":"refused","reasonKind":"bookkeeping","reason":"referenceUsed","postingId":"{{credit.Id}}"}""");

        await OnDay(5);
        var undone = await Program.Post("/operator/core/reversals", $$"""{ "postingReference": "OP-undo-1", "reversesPostingId": "{{credit.Id}}" }""");
        var reversal = (await Postings.Read(PostingReference.Of("OP-undo-1"), CancellationToken.None))!;
        Assert.That(undone, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"posted","postingId":"{{reversal.Id}}","bookingDate":"2027-03-05","valueDate":"2027-03-02"}""")));
    }

    [Test]
    public async Task The_balance_of_an_account_on_a_value_date_is_given_as_the_books_stand()
    {
        await InFastForward();
        await Start();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(2);
        var later = await NewAccount();
        await Posted(Credit(account, NzdOf(50m), cash));
        await OnDay(4);
        await Posted(Debit(account, NzdOf(130.5m), cash, valueDate: Day(1)));
        var nobodys = AccountNumber.Of($"{account.Value[..^3]}001");

        await Answers(Balance(account, "2027-03-01"), Found(account, "2027-03-01", "100.00", "130.50", "-30.50"));
        await Answers(Balance(account, "2027-03-04"), Found(account, "2027-03-04", "150.00", "130.50", "19.50"));
        await Answers(Balance(nobodys, "2027-03-01"), """{"outcome":"unknownAccount"}""");
        await Answers(Balance(later, "2027-03-01"), """{"outcome":"valueDateBeforeOpening","openedDate":"2027-03-02"}""");
        await Answers(Balance(account, "2027-03-05"), """{"outcome":"valueDateAfterBusinessDate","businessDate":"2027-03-04"}""");
    }

    [Test]
    public async Task The_balance_of_an_account_on_a_value_date_is_given_as_the_books_stood_at_a_close()
    {
        await InFastForward();
        await Start();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(2);
        var later = await NewAccount();
        await OnDay(4);
        await Posted(Credit(account, NzdOf(50m), cash, valueDate: Day(2)));

        await Answers(At(account, "2027-03-02", "2027-03-03"), Found(account, "2027-03-02", "100.00", "0.00", "100.00", "2027-03-03"));
        await Answers(At(account, "2027-03-02", "2027-03-04"), """{"outcome":"notClosed","businessDate":"2027-03-04"}""");
        await Answers(At(account, "2027-03-02", "2027-03-09"), """{"outcome":"unknownBusinessDate"}""");
        await Answers(At(account, "2027-03-03", "2027-03-02"), """{"outcome":"valueDateAfterBusinessDate","businessDate":"2027-03-02"}""");
        await Answers(At(later, "2027-03-01", "2027-03-02"), """{"outcome":"valueDateBeforeOpening","openedDate":"2027-03-02"}""");
        AssertInvalid(await At(account, "2027-03-02", "2027-3-1"), "businessDate");

        Task<(HttpStatusCode, string)> At(AccountNumber number, string valueDate, string businessDate) => Balance(number, valueDate, businessDate);
    }

    [Test]
    public async Task A_value_in_the_path_of_a_balance_that_is_outside_its_form_answers_400()
    {
        await OnTheSharedDatabase();
        await Start();
        var account = await NewAccount();

        foreach (var close in new[] { string.Empty, "/closed-business-dates/2030-01-01" })
        {
            AssertInvalid(await Program.Get($"{Accounts}/{account}/balances/2030-1-1{close}"), "valueDate");
            AssertInvalid(await Program.Get($"{Accounts}/{account}/balances/2030-02-30{close}"), "valueDate");
            AssertInvalid(await Program.Get($"{Accounts}/99-0001-0500008-000/balances/2030-01-01{close}"), "accountNumber");
            AssertError(await Program.Get($"{Accounts}/{account}/balances/2030-01-01{close}?asAt=2030-01-01"), HttpStatusCode.BadRequest, "invalidRequest");
        }
    }

    [Test]
    public async Task With_no_business_date_no_account_is_there_to_have_a_balance()
    {
        await Empty();
        await Start();

        var account = AccountNumber.Of("99-0001-0500007-000");
        await Answers(Balance(account, "2027-03-01"), """{"outcome":"unknownAccount"}""");
        await Answers(Balance(account, "2027-03-01", "2027-03-01"), """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task With_no_good_credential_each_balance_answers_401()
    {
        await OnTheSharedDatabase();
        await Start();
        WithNoGoodCredential();

        var account = AccountNumber.Of("99-0001-0500007-000");
        Assert.That((await Balance(account, "2030-01-01")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await Balance(account, "2030-01-01", "2030-01-01")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private Task<(HttpStatusCode Status, string Body)> Balance(AccountNumber account, string valueDate, string? closed = null) =>
        Program.Get($"{Accounts}/{account}/balances/{valueDate}{(closed is null ? string.Empty : $"/closed-business-dates/{closed}")}");

    private static string Found(AccountNumber account, string valueDate, string credits, string debits, string balance, string? closed = null)
    {
        var businessDate = closed is null ? string.Empty : $"\"businessDate\":\"{closed}\",";
        return $$$"""{"outcome":"found","accountNumber":"{{{account}}}","valueDate":"{{{valueDate}}}",{{{businessDate}}}"credits":{"amount":"{{{credits}}}","currency":"NZD"},"debits":{"amount":"{{{debits}}}","currency":"NZD"},"balance":{"amount":"{{{balance}}}","currency":"NZD"}}""";
    }

    private static JsonObject OfAnAccount(string reference, AccountNumber account, GlAccountNumber otherSide, string valueDate) => new()
    {
        ["postingReference"] = reference,
        ["accountNumber"] = account.Value,
        ["amount"] = new JsonObject { ["amount"] = "1.00", ["currency"] = "NZD" },
        ["glAccountNumber"] = otherSide.Value,
        ["valueDate"] = valueDate,
    };

    private static JsonObject Transfer(string reference, AccountNumber from, AccountNumber to, string valueDate) => new()
    {
        ["postingReference"] = reference,
        ["fromAccountNumber"] = from.Value,
        ["toAccountNumber"] = to.Value,
        ["amount"] = new JsonObject { ["amount"] = "1.00", ["currency"] = "NZD" },
        ["valueDate"] = valueDate,
    };

    private static string NewOperatorReference() => $"OP-{Guid.NewGuid():N}";
}
