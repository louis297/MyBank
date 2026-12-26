using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// PE3 R30 and PE5 R21: the check finds each way in which the record of the runs is not whole. The tests write the wrong rows themselves, as the owner login,
/// into a database of their own: a run would write none of them.
/// </summary>
[Parallelizable(ParallelScope.Children)]
public sealed class EodRunsTests
{
    private const string At = "'2027-03-01T02:00:00+00:00'";
    private const string Proof = "EOD-PROOF-2027-03-01";

    private static readonly FirstBusinessDate First = new(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward);

    [Test]
    public async Task Dates_that_the_fixture_closed_are_whole_also_when_an_operator_proved_the_books_beside()
    {
        await using var database = await TestRun.FreshDatabase(first: First);
        await Sql.Scalar(database.Owner, ProofRun("another"));

        await database.MoveTheBusinessDateOn(2);

        Assert.That(await EodRuns.Problems(database), Is.Empty);
    }

    [Test]
    public async Task A_core_that_was_never_started_is_whole()
    {
        await using var database = await TestRun.FreshDatabase();

        Assert.That(await EodRuns.Problems(database), Is.Empty);
    }

    [Test]
    public async Task A_step_that_is_under_way_is_whole()
    {
        await using var database = await TestRun.FreshDatabase(first: First);
        await Closing(database).Start(First.Date, CancellationToken.None);
        await Sql.Scalar(database.Owner, Begun("one"));

        Assert.That(await EodRuns.Problems(database), Is.Empty);
    }

    /// <summary>What a test writes of 2027-03-01, which the ledger alone has closed, and the one line that the check gives.</summary>
    private static IEnumerable<TestCaseData> Wrong()
    {
        yield return Case("A step that did not end", "the step one of 2027-03-01: it began and did not end, and the date is closed.", Begun("one"));
        yield return Case(
            "A proof step before another step",
            "the step proveBooks of 2027-03-01: it began before the step after.",
            Begun("before"), Ended("before", 0), Begun("proveBooks"), Ended("proveBooks", 0), Begun("after"), Ended("after", 0), ProofRun(Proof));
        yield return Case(
            "A proof step with no proof run",
            "the step proveBooks of 2027-03-01: it ended, and no proof run has the request id EOD-PROOF-2027-03-01.",
            Begun("proveBooks"), Ended("proveBooks", 0), ProofRun("another"));
        yield return Case(
            "A proof run of another date",
            "the step proveBooks of 2027-03-01: its proof run was made on 2027-03-02.",
            Begun("proveBooks"), Ended("proveBooks", 0), ProofRun(Proof, runOn: "2027-03-02"));
        yield return Case(
            "A proof run that somebody else asked for",
            "the step proveBooks of 2027-03-01: its proof run was asked for by local.",
            Begun("proveBooks"), Ended("proveBooks", 0), ProofRun(Proof, runBy: "local"));
        yield return Case(
            "A count that is not that of the proof run",
            "the step proveBooks of 2027-03-01: it counted 5, and its proof run found 6 things that differ.",
            Begun("proveBooks"), Ended("proveBooks", 5), ProofRun(Proof, found: (1, 2, 3)));
        yield return Case(
            "A proof run of EOD's with no step",
            "the step proveBooks of 2027-03-04: it did not begin, and there is a proof run EOD-PROOF-2027-03-04.",
            ProofRun("EOD-PROOF-2027-03-04"));
        yield return Case(
            "A request id of EOD's that no step asks under",
            "the proof run EOD-1: no step of EOD asks for one under this request id.",
            ProofRun("EOD-1"));
    }

    private static TestCaseData Case(string name, string expected, params string[] statements) => new TestCaseData(expected, statements).SetName(name);

    [TestCaseSource(nameof(Wrong))]
    public async Task The_check_names_the_date_and_the_step_that_are_wrong(string expected, string[] statements)
    {
        await using var database = await TestRun.FreshDatabase(first: First);
        await Closing(database).Start(First.Date, CancellationToken.None);
        await Closing(database).Finish(First.Date, CancellationToken.None);
        foreach (var statement in statements)
        {
            await Sql.Scalar(database.Owner, statement);
        }

        Assert.That(await EodRuns.Problems(database), Is.EqualTo(new[] { expected }));
    }

    /// <summary>PE5 R21: the dormancy step counts the changes of state that EOD made for its date.</summary>
    [Test]
    public async Task A_dormancy_step_that_did_not_count_the_changes_of_state_of_EOD_is_found()
    {
        await using var database = await TestRun.FreshDatabase(first: First, currencies: [Currency.FromCode("NZD")]);
        var account = await database.OpenAccount(Currency.FromCode("NZD"));
        await Closing(database).Start(First.Date, CancellationToken.None);
        await Closing(database).Finish(First.Date, CancellationToken.None);
        foreach (var statement in new[]
        {
            Begun("makeDormant"), Ended("makeDormant", 2), Change("open", "dormant", "2027-03-01", "local"), Change("dormant", "open", "2027-03-01", "local"),
            Change("open", "dormant", "2027-03-01", "eod"), Change("dormant", "open", "2027-03-02", "eod"),
        })
        {
            await Sql.Scalar(database.Owner, statement);
        }

        Assert.That(await EodRuns.Problems(database), Is.EqualTo(new[] { "the step makeDormant of 2027-03-01: it counted 2, and eod asked for 1 of the changes of state of that date." }));

        await Sql.Scalar(database.Owner, "UPDATE core.EodStepEnded SET Counted = 1");

        Assert.That(await EodRuns.Problems(database), Is.Empty);

        string Change(string from, string to, string on, string by) =>
            "INSERT INTO core.AccountStateChange (AccountId, FromState, ToState, Reason, ChangedOn, ChangedBy, ChangedAt, RequestId) " +
            $"SELECT AccountId, N'{from}', N'{to}', N'Test change', '{on}', N'{by}', {At}, CONVERT(nvarchar(35), ABS(CHECKSUM(NEWID()))) FROM core.Account WHERE AccountNumber = N'{account}'";
    }

    private static string Begun(string step) => $"INSERT INTO core.EodStepBegun (BusinessDate, Step, DateState, BegunAt) VALUES ('2027-03-01', N'{step}', N'closing', {At})";

    private static string Ended(string step, int counted) =>
        $"INSERT INTO core.EodStepEnded (EodStepId, Counted, EndedAt) SELECT EodStepId, {counted}, {At} FROM core.EodStepBegun WHERE Step = N'{step}'";

    private static string ProofRun(string request, string runOn = "2027-03-01", string runBy = "eod", (int Currencies, int GlAccounts, int Accounts) found = default) =>
        "INSERT INTO core.ProofRun (RequestId, RunOn, Books, UnbalancedCurrencies, DifferingGlAccounts, DifferingAccounts, RunBy, RunAt) " +
        $"VALUES (N'{request}', '{runOn}', N'{(found == default ? "agree" : "differ")}', {found.Currencies}, {found.GlAccounts}, {found.Accounts}, N'{runBy}', {At})";

    private static BusinessDateClosing Closing(TestDatabase database) => new(
        LedgerStore.Transactions(database.Core), new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System, NullLogger<BusinessDateClosing>.Instance);
}
