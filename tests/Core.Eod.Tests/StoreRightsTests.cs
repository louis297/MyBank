using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Core.Eod.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Eod.Tests;

/// <summary>
/// PE3 R2 to R4: what the database keeps of the record of a run, whatever the code does. Each test is connected as the module login and writes
/// the rows of the record itself, on a fresh database whose history the ledger wrote: 2027-03-01 is closing.
/// </summary>
public sealed class StoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const string At = "'2027-03-01T03:00:00+00:00'";

    private static readonly BusinessDate First = BusinessDate.Of(2027, 3, 1);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero));

    private TestDatabase? _made;

    private TestDatabase Database => _made ?? throw new InvalidOperationException("The test made no database.");

    [SetUp]
    public async Task TheDateIsClosing()
    {
        _made = await TestRun.FreshDatabase(first: new FirstBusinessDate(First, CalendarMode.FastForward, _clock));
        var closing = new BusinessDateClosing(
            LedgerStore.Transactions(Database.Core), new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), _clock, NullLogger<BusinessDateClosing>.Instance);
        Assert.That(await closing.Start(First, CancellationToken.None), Is.InstanceOf<StartCloseOutcome.Started>());
    }

    [TearDown]
    public async Task LetTheDatabaseGo()
    {
        if (_made is not null)
        {
            await _made.DisposeAsync();
        }
    }

    [Test]
    public async Task The_model_writes_that_a_step_began_and_ended_and_reads_both_back()
    {
        var at = _clock.GetUtcNow();
        await using (var context = EodStore.Contexts(Database.Core).Create())
        {
            var begun = new EodStepBegunRecord { BusinessDate = First, Step = "one", BegunAt = at };
            context.Add(begun);
            await context.SaveChangesAsync();
            context.Add(new EodStepEndedRecord { EodStepId = begun.EodStepId, Counted = 3, EndedAt = at.AddSeconds(1) });
            await context.SaveChangesAsync();
        }

        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(BusinessDate, ' ', Step, ' ', DateState) FROM core.EodStepBegun"), Is.EqualTo("2027-03-01 one closing"));
        await using var again = EodStore.Contexts(Database.Core).Create();
        var its = await again.StepsBegun.AsNoTracking().SingleAsync(row => row.BusinessDate == First);
        var end = await again.StepsEnded.AsNoTracking().SingleAsync();
        Assert.That((its.Step, its.BegunAt), Is.EqualTo(("one", at)));
        Assert.That((end.EodStepId, end.Counted, end.EndedAt), Is.EqualTo((its.EodStepId, 3L, at.AddSeconds(1))));
    }

    [Test]
    public async Task A_step_begins_once_for_a_date_and_ends_once()
    {
        await Succeeds(Begun("one"));
        await Succeeds(Begun("two"));
        await Succeeds(Ended("one"));

        Assert.That(await ErrorOf(Database.Core, Begun("one")), Is.EqualTo(KeyBroken));
        Assert.That(await ErrorOf(Database.Core, Ended("one")), Is.EqualTo(KeyBroken));
    }

    [Test]
    public async Task A_step_of_a_date_that_never_began_to_close_is_refused()
    {
        Assert.That(await ErrorOf(Database.Core, Begun("one", date: "2027-03-02")), Is.EqualTo(ConstraintBroken), "a date that the core does not have");

        await using var open = await TestRun.FreshDatabase(first: new FirstBusinessDate(First, CalendarMode.FastForward, _clock));
        Assert.That(await ErrorOf(open.Core, Begun("one")), Is.EqualTo(ConstraintBroken), "a date that is open");
        Assert.That(await ErrorOf(open.Core, Begun("one", state: "open")), Is.EqualTo(ConstraintBroken), "a step that says that its date is open");
    }

    [Test]
    public async Task A_step_with_no_name_and_an_end_that_says_nothing_true_are_refused()
    {
        await Succeeds(Begun("one"));

        Assert.That(await ErrorOf(Database.Core, Begun(string.Empty)), Is.EqualTo(ConstraintBroken), "a step with no name");
        Assert.That(await ErrorOf(Database.Core, $"INSERT INTO core.EodStepEnded (EodStepId, Counted, EndedAt) VALUES (999, 0, {At})"), Is.EqualTo(ConstraintBroken), "the end of no step");
        Assert.That(await ErrorOf(Database.Core, Ended("one", counted: -1)), Is.EqualTo(ConstraintBroken), "a count below zero");
    }

    [Test]
    public async Task The_record_is_never_changed_or_removed()
    {
        await Succeeds(Begun("one"));
        await Succeeds(Ended("one"));

        foreach (var (table, column) in new[] { ("EodStepBegun", "Step"), ("EodStepBegun", "BegunAt"), ("EodStepEnded", "Counted") })
        {
            Assert.That(await ErrorOf(Database.Core, $"UPDATE core.{table} SET {column} = {column}"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf(Database.Core, $"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task Another_module_does_not_read_the_record() =>
        Assert.That(await ErrorOf(Database.Channels, "SELECT * FROM core.EodStepBegun"), Is.EqualTo(PermissionDenied));

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, statement);

    private static string Begun(string step, string date = "2027-03-01", string state = "closing") =>
        $"INSERT INTO core.EodStepBegun (BusinessDate, Step, DateState, BegunAt) VALUES ('{date}', N'{step}', N'{state}', {At})";

    private static string Ended(string step, int counted = 0) =>
        $"INSERT INTO core.EodStepEnded (EodStepId, Counted, EndedAt) SELECT EodStepId, {counted}, {At} FROM core.EodStepBegun WHERE Step = N'{step}'";
}
