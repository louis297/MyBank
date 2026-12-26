using System.Net;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL6 R16: the routes of the comparison and of a proof run, in the operator frame. Ana is the operator.</summary>
public sealed class ProofRouteTests : OperatorRouteFixture
{
    private const string Comparison = "/operator/core/subledger-comparison";
    private const string ProofRunsPath = "/operator/core/proof-runs";

    private static string Amount(string amount) => $$"""{"amount":"{{amount}}","currency":"NZD"}""";

    /// <summary>The comparison on the wire, of deposits alone.</summary>
    private static string OfDeposits(int accounts, string kept, string gl, string difference, bool agrees, int differing, string more) =>
        $$"""{"outcome":"found","agrees":{{(agrees && differing == 0 ? "true" : "false")}},"glAccounts":[{"glAccountNumber":"2010-NZD","currency":"NZD","accounts":{{accounts}},"keptBalances":{{Amount(kept)}},"glBalance":{{Amount(gl)}},"difference":{{Amount(difference)}},"agrees":{{(agrees ? "true" : "false")}}}],"differingAccounts":{{differing}},"accounts":[{{more}}]}""";

    [Test]
    public async Task The_comparison_is_given_with_the_accounts_that_differ()
    {
        await ACore();
        await Start();
        var account = await AccountWith(500m);
        await Placed(PlaceHold(account, NzdOf(20m)));
        await Answers(Program.Get(Comparison), OfDeposits(1, "500.00", "500.00", "0.00", agrees: true, differing: 0, string.Empty));

        await WriteBalance(account, "KeptBalance = 500.01, AmountOnHold = 30, UnusedSince = '2027-03-09'");
        await Database.WritePosting(First, PostingLine.Of(Cash1, Side.Debit, NzdOf(25m)), PostingLine.Of(Deposits1, Side.Credit, NzdOf(25m), AccountId.Of(999), LineNumber.Of(1)));

        await Answers(Program.Get(Comparison), OfDeposits(
            1, "500.01", "525.00", "-24.99", agrees: false, differing: 2,
            $$"""{"accountId":"{{await IdOf(account)}}","accountNumber":"{{account}}","glAccountNumber":"2010-NZD","differences":["keptBalance","amountOnHold","unusedSince"],"keptBalance":{{Amount("500.01")}},"linesBalance":{{Amount("500.00")}},"amountOnHold":{{Amount("30.00")}},"holdsInPlace":{{Amount("20.00")}},"unusedSinceDate":"2027-03-09","recordsUnusedSinceDate":"2027-03-01"},{"accountId":"999","glAccountNumber":"2010-NZD","differences":["noAccount"]}"""));
    }

    [Test]
    public async Task The_books_are_proved_once_for_a_request_id_under_the_operators_name()
    {
        await ACore();
        await Start();
        await PaidIn();
        await AccountWith(500m);

        var answer = await Program.Post(ProofRunsPath, """{ "requestId": "2027-03-01-proof-1" }""");

        var row = (await ProofRuns()).Single();
        Assert.That((row.RequestId, row.RunBy), Is.EqualTo(("2027-03-01-proof-1", "ana")));
        string Its(string outcome) =>
            $$"""{"outcome":"{{outcome}}","proofRunId":"{{row.ProofRunId}}","books":"agree","runDate":"2027-03-01","runBy":"ana","runDateTime":"2027-03-01T02:00:00Z","unbalancedCurrencies":0,"differingGlAccounts":0,"differingAccounts":0}""";
        Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, Its("recorded"))));
        await Answers(Program.Post(ProofRunsPath, """{ "requestId": "2027-03-01-proof-1" }"""), Its("alreadyRecorded"));
        Assert.That((await ProofRuns()).Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Books_that_differ_are_a_result()
    {
        await ACore();
        await Start();
        await WriteBalance(await AccountWith(500m), "KeptBalance = 500.01");

        var (status, body) = await Program.Post(ProofRunsPath, """{ "requestId": "2027-03-01-proof-2" }""");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        Assert.That(body, Does.StartWith("""{"outcome":"recorded",""").And.Contain(""","books":"differ",""").And.EndsWith(""","unbalancedCurrencies":0,"differingGlAccounts":1,"differingAccounts":1}"""));
    }

    [Test]
    public async Task With_no_business_date_there_is_nothing_to_compare_and_nothing_to_prove()
    {
        await Empty();
        await Start();

        await Answers(Program.Get(Comparison), """{"outcome":"found","agrees":true,"glAccounts":[],"differingAccounts":0,"accounts":[]}""");
        await Answers(Program.Post(ProofRunsPath, """{ "requestId": "2027-03-01-proof-1" }"""), """{"outcome":"noBusinessDate"}""");
        Assert.That(await ProofRuns(), Is.Empty);
    }

    [TestCase("{}", "requestId")]
    [TestCase("""{ "requestId": "" }""", "requestId")]
    [TestCase("""{ "requestId": "123456789012345678901234567890123456" }""", "requestId")]
    [TestCase("""{ "requestId": null }""", "requestId")]
    [TestCase("""{ "requestId": "EOD-PROOF-2027-03-01" }""", "requestId")]
    [TestCase("""{ "requestId": "EOD-1" }""", "requestId")]
    [TestCase("""{ "requestId": "2027-03-01-proof-1", "businessDate": "2027-03-01" }""", "businessDate")]
    public async Task A_proof_run_outside_its_form_answers_400_and_writes_nothing(string body, string named)
    {
        await ACore();
        await Start();

        AssertInvalid(await Program.Post(ProofRunsPath, body), named);
        AssertError(await Program.Post(ProofRunsPath, "null"), HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(await ProofRuns(), Is.Empty);
    }

    /// <summary>PE3 R20: only a request id that begins with the four characters EOD- is EOD's.</summary>
    [Test]
    public async Task A_request_id_that_does_not_begin_as_eods_do_is_the_operators()
    {
        await ACore();
        await Start();

        foreach (var request in new[] { "eod-1", "XEOD-1", "EOD1" })
        {
            var (status, body) = await Program.Post(ProofRunsPath, $$"""{ "requestId": "{{request}}" }""");
            Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
            Assert.That(body, Does.StartWith("""{"outcome":"recorded","""), request);
        }
    }

    [Test]
    public async Task The_comparison_takes_no_query_parameter()
    {
        await ACore();
        await Start();

        AssertError(await Program.Get($"{Comparison}?glAccountNumber=2010-NZD"), HttpStatusCode.BadRequest, "invalidRequest");
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await ACore();
        await Start();
        WithNoGoodCredential();

        Assert.That((await Program.Get(Comparison)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await Program.Post(ProofRunsPath, """{ "requestId": "2027-03-01-proof-1" }""")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await ProofRuns(), Is.Empty);
    }
}
