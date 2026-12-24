using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Ledger.Tests;

/// <summary>
/// CL1 R5 to R7: what the database keeps of the business date, whatever the code does. Each test is connected as the module login
/// and writes its rows itself, in a database of its own. A test whose every statement is refused uses the shared one.
/// </summary>
public sealed class StoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const string Ended = "'2027-03-01T03:00:00+00:00'";

    private TestDatabase? _made;

    private TestDatabase Database => _made ?? throw new InvalidOperationException("The test made no database.");

    [TearDown]
    public async Task LetTheDatabaseGo()
    {
        if (_made is not null)
        {
            await _made.DisposeAsync();
        }
    }

    [Test]
    public async Task The_model_writes_a_row_of_each_table_and_reads_it_back()
    {
        _made = await TestRun.FreshDatabase();
        var date = BusinessDate.Of(2027, 3, 1);
        var at = new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);
        await using (var context = LedgerStore.Contexts(Database.Core).Create())
        {
            context.Add(new FirstBusinessDateRecord { BusinessDate = date, CalendarMode = CalendarMode.FastForward, SetBy = "local", SetAt = at });
            context.Add(new BusinessDateChangeRecord { BusinessDate = date, State = BusinessDateState.Open, ChangedAt = at });
            context.Add(new CloseRequestRecord
            {
                BusinessDate = date, RequestedBy = "local", RequestedAt = at, State = CloseRequestState.Refused, RefusalReason = CloseRefusalReason.NotDue, EndedAt = at,
            });
            await context.SaveChangesAsync();
        }

        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(BusinessDate, ' ', CalendarMode, ' ', SetBy) FROM core.FirstBusinessDate"), Is.EqualTo("2027-03-01 fastForward local"));
        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(BusinessDate, ' ', State) FROM core.BusinessDateChange"), Is.EqualTo("2027-03-01 open"));
        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(State, ' ', RefusalReason) FROM core.BusinessDateCloseRequest"), Is.EqualTo("refused notDue"));

        await using var again = LedgerStore.Contexts(Database.Core).Create();
        var first = await again.FirstBusinessDates.SingleAsync();
        var change = await again.BusinessDateChanges.SingleAsync(row => row.State == BusinessDateState.Open);
        var request = await again.CloseRequests.SingleAsync(row => row.State == CloseRequestState.Refused);
        Assert.That((first.BusinessDate, first.CalendarMode, first.SetBy, first.SetAt), Is.EqualTo((date, CalendarMode.FastForward, "local", at)));
        Assert.That((change.BusinessDate, change.ChangedAt), Is.EqualTo((date, at)));
        Assert.That((request.RefusalReason, request.EndedAt), Is.EqualTo(((CloseRefusalReason?)CloseRefusalReason.NotDue, (DateTimeOffset?)at)));
    }

    [Test]
    public async Task The_first_business_date_and_the_history_are_never_changed_or_removed()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(First());
        await Succeeds(Change("open"));

        foreach (var (table, column) in new[] { ("FirstBusinessDate", "SetBy"), ("FirstBusinessDate", "CalendarMode"), ("BusinessDateChange", "ChangedAt") })
        {
            Assert.That(await ErrorOf(Database.Core, $"UPDATE core.{table} SET {column} = {column}"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf(Database.Core, $"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task A_close_request_is_brought_to_its_outcome_and_never_removed()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(Request("requested"));

        Assert.That(await ErrorOf(Database.Core, "DELETE FROM core.BusinessDateCloseRequest"), Is.EqualTo(PermissionDenied));
        await Succeeds($"UPDATE core.BusinessDateCloseRequest SET State = N'done', EndedAt = {Ended}");
    }

    [Test]
    public async Task There_is_one_first_business_date()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(First());

        Assert.That(await ErrorOf(Database.Core, First(oneRow: 1)), Is.EqualTo(KeyBroken));
        Assert.That(await ErrorOf(Database.Core, First(oneRow: 2)), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task A_first_business_date_with_another_mode_or_with_no_name_is_refused()
    {
        _made = await TestRun.FreshDatabase();

        Assert.That(await ErrorOf(Database.Core, First(mode: "fastforward")), Is.EqualTo(ConstraintBroken), "a mode in other letters");
        Assert.That(await ErrorOf(Database.Core, First(mode: string.Empty)), Is.EqualTo(ConstraintBroken), "no mode");
        Assert.That(await ErrorOf(Database.Core, First(setBy: string.Empty)), Is.EqualTo(ConstraintBroken), "no name");
    }

    [Test]
    public async Task A_date_has_one_row_for_each_state_in_the_words_of_the_table()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(Change("open"));
        await Succeeds(Change("closing"));
        await Succeeds(Change("closed"));

        Assert.That(await ErrorOf(Database.Core, Change("open")), Is.EqualTo(KeyBroken));
        Assert.That(await ErrorOf(Database.Core, Change("Open")), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task There_is_one_close_request_for_a_date()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(Request("requested"));

        Assert.That(await ErrorOf(Database.Core, Request("requested")), Is.EqualTo(KeyBroken));
    }

    [TestCase("refused", null, true, TestName = "Refused with no reason")]
    [TestCase("refused", "notDue", false, TestName = "Refused with no end")]
    [TestCase("refused", "other", true, TestName = "Refused with another reason")]
    [TestCase("done", "notDue", true, TestName = "Done with a reason")]
    [TestCase("done", null, false, TestName = "Done with no end")]
    [TestCase("requested", null, true, TestName = "Requested with an end")]
    [TestCase("requested", "notDue", false, TestName = "Requested with a reason")]
    [TestCase("Done", null, true, TestName = "A state in other letters")]
    public async Task A_close_request_whose_state_and_outcome_disagree_is_refused(string state, string? reason, bool ended) =>
        Assert.That(await ErrorOf((await TestRun.SharedDatabase()).Core, Request(state, reason, ended)), Is.EqualTo(ConstraintBroken));

    [Test]
    public async Task Another_module_does_not_read_the_history() =>
        Assert.That(await ErrorOf((await TestRun.SharedDatabase()).Channels, "SELECT * FROM core.BusinessDateChange"), Is.EqualTo(PermissionDenied));

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, statement);

    private static string First(int oneRow = 1, string mode = "fastForward", string setBy = "local") =>
        "INSERT INTO core.FirstBusinessDate (OneRow, BusinessDate, CalendarMode, SetBy, SetAt) " +
        $"VALUES ({oneRow}, '2027-03-01', N'{mode}', N'{setBy}', '2027-03-01T02:00:00+00:00')";

    private static string Change(string state) =>
        $"INSERT INTO core.BusinessDateChange (BusinessDate, State, ChangedAt) VALUES ('2027-03-01', N'{state}', '2027-03-01T02:00:00+00:00')";

    private static string Request(string state, string? reason = null, bool ended = false) =>
        "INSERT INTO core.BusinessDateCloseRequest (BusinessDate, RequestedBy, RequestedAt, State, RefusalReason, EndedAt) " +
        $"VALUES ('2027-03-01', N'local', '2027-03-01T02:00:00+00:00', N'{state}', {(reason is null ? "NULL" : $"N'{reason}'")}, {(ended ? Ended : "NULL")})";
}
