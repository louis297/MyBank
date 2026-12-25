using System.Net;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE3 R21, and R26 for its route: the proof runs, in pages of 100.</summary>
public sealed class ProofRunsReadingTests : OperatorRouteFixture
{
    private const string Pages = "/operator/core/proof-runs";

    private ProofRunsReading Reading => new(AccountsStore.Contexts(Database.Core));

    [Test]
    public async Task Each_page_gives_a_hundred_after_the_last_and_says_whether_there_are_more()
    {
        await ACore();
        await Write250();

        var pages = new List<(long First, long Last, int Count, bool More)>();
        for (long after = 0, more = 1; more == 1;)
        {
            var page = await Read(after);
            pages.Add((page.Runs[0].Run.Id.Value, page.Runs[^1].Run.Id.Value, page.Runs.Count, page.More));
            (after, more) = (page.Runs[^1].Run.Id.Value, page.More ? 1 : 0);
        }

        Assert.That(pages, Is.EqualTo(new[] { (1L, 100L, 100, true), (101, 200, 100, true), (201, 250, 50, false) }));
        await AssertNone(250);
        Assert.That((await Read(150)).More, Is.False, "the last hundred, to the last one");
        Assert.That((await Read(149)).More, Is.True);
    }

    [Test]
    public async Task Each_has_its_request_id_and_what_was_recorded_also_while_the_date_is_closing()
    {
        await ACore();
        var account = await AccountWith(500m);
        var (first, second) = (NewRequest(), NewRequest());
        var agree = await Recorded(Prove(first));
        await WriteBalance(account, "KeptBalance = 500.01");
        var differ = await Recorded(Prove(second, askedBy: "ana"));
        await StartAlone();

        var page = await Read(0);

        Assert.That(page.Runs, Is.EqualTo(new[] { new RequestedProofRun(first, agree), new RequestedProofRun(second, differ) }));
        Assert.That(page.More, Is.False);
    }

    [Test]
    public async Task A_core_with_no_proof_run_gives_none()
    {
        await ACore();

        await AssertNone(0);
        Assert.That(() => Read(-1), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task The_route_gives_a_page()
    {
        await ACore();
        await Start();
        await Answers(Program.Get($"{Pages}/0"), """{"outcome":"found","proofRuns":[],"more":false}""");
        await AccountWith(500m);
        var id = (await Recorded(Prove(RequestId.Of("EOD-PROOF-2027-03-01"), askedBy: "eod"))).Id;

        await Answers(
            Program.Get($"{Pages}/0"),
            $$"""{"outcome":"found","proofRuns":[{"proofRunId":"{{id}}","requestId":"EOD-PROOF-2027-03-01","runDate":"2027-03-01","books":"agree","unbalancedCurrencies":0,"differingGlAccounts":0,"differingAccounts":0,"runBy":"eod","runDateTime":"2027-03-01T02:00:00Z"}],"more":false}""");
        await Answers(Program.Get($"{Pages}/{id}"), """{"outcome":"found","proofRuns":[],"more":false}""");
        await Answers(Program.Get($"{Pages}/999999999999999999"), """{"outcome":"found","proofRuns":[],"more":false}""");
    }

    [Test]
    public async Task The_route_says_that_there_are_more()
    {
        await ACore();
        await Start();
        await Write250();

        Assert.That((await Program.Get($"{Pages}/100")).Body, Does.Contain("\"proofRunId\":\"200\"").And.Not.Contain("\"proofRunId\":\"201\"").And.EndsWith("\"more\":true}"));
    }

    [Test]
    public async Task An_id_outside_its_form_answers_400()
    {
        await ACore();
        await Start();

        foreach (var after in new[] { "x", "-1", "+1", "01", "1.5", "1000000000000000000" })
        {
            AssertInvalid(await Program.Get($"{Pages}/{after}"), "afterProofRunId");
        }

        AssertError(await Program.Get($"{Pages}/0?limit=5"), HttpStatusCode.BadRequest, "invalidRequest");
        WithNoGoodCredential();
        Assert.That((await Program.Get($"{Pages}/0")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private Task<ProofRunPage> Read(long after) => Reading.Read(after, CancellationToken.None);

    private async Task AssertNone(long after)
    {
        var page = await Read(after);
        Assert.That((page.Runs.Count, page.More), Is.EqualTo((0, false)));
    }

    /// <summary>Writes 250 proof runs past the use case, as the module login. The ids are 1 to 250.</summary>
    private async Task Write250() => Assert.That(
        await ErrorOf(
            Database.Core,
            "INSERT core.ProofRun (RequestId, RunOn, Books, UnbalancedCurrencies, DifferingGlAccounts, DifferingAccounts, RunBy, RunAt) " +
            "SELECT CONCAT(N'T-', value), '2027-03-01', N'agree', 0, 0, 0, N'local', '2027-03-01T02:00:00Z' FROM GENERATE_SERIES(1, 250) ORDER BY value"),
        Is.Null);
}
