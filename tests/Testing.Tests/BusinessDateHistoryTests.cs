using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>CL1 R31: the check finds each way in which a history is not whole. The tests write the rows themselves, as the owner login.</summary>
public sealed class BusinessDateHistoryTests
{
    // Each row as its date, its state and the hour at which it was written.
    private const string Whole = "01 open 1, 01 closing 2, 01 closed 3, 02 open 3, 02 closing 4";

    [Test]
    public async Task A_core_that_was_never_started_has_nothing_wrong()
    {
        await using var database = await TestRun.FreshDatabase();

        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
    }

    [TestCase(Whole, null, TestName = "A whole history")]
    [TestCase("01 open 1, 01 closed 3, 02 open 3", "2027-03-01", TestName = "A date that was closed and never closing")]
    [TestCase("01 open 1, 01 closing 2, 02 open 3", "2027-03-01", TestName = "A date before the latest that was not closed")]
    [TestCase("01 open 1, 01 closing 2, 01 closed 3, 03 open 3", "2027-03-03", TestName = "A gap of one day")]
    [TestCase("01 open 1, 01 closing 2, 01 closed 3", "2027-03-01", TestName = "A latest date that is closed")]
    [TestCase("01 open 1, 01 closing 2, 01 closed 3, 02 closing 3", "2027-03-02", TestName = "A latest date that was never opened")]
    [TestCase("02 open 1", "2027-03-02", TestName = "A first row that is not the first business date")]
    [TestCase("01 open 1, 01 closing 2, 01 closed 3, 02 open 4", "2027-03-01", TestName = "A date that was closed at another instant than the next was opened")]
    [TestCase("", "2027-03-01", TestName = "A first business date and no history")]
    public async Task The_check_names_the_date_that_is_wrong(string rows, string? date)
    {
        await using var database = await TestRun.FreshDatabase();
        await Sql.Scalar(database.Owner, """
            INSERT INTO core.FirstBusinessDate (OneRow, BusinessDate, CalendarMode, SetBy, SetAt)
            VALUES (1, '2027-03-01', N'fastForward', N'test', '2027-01-01T01:00:00+00:00')
            """);
        await Write(database, rows);

        var problems = await BusinessDateHistory.Problems(database);

        Assert.That(problems, date is null ? Is.Empty : Has.Count.EqualTo(1).And.One.Contains(date));
    }

    [Test]
    public async Task A_history_with_no_first_business_date_is_wrong()
    {
        await using var database = await TestRun.FreshDatabase();
        await Write(database, "01 open 1");

        Assert.That(await BusinessDateHistory.Problems(database), Has.One.Contains("2027-03-01"));
    }

    private static async Task Write(TestDatabase database, string rows)
    {
        foreach (var row in rows.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split(' ')))
        {
            await Sql.Scalar(
                database.Owner,
                $"INSERT INTO core.BusinessDateChange (BusinessDate, State, ChangedAt) VALUES ('2027-03-{row[0]}', N'{row[1]}', '2027-01-01T0{row[2]}:00:00+00:00')");
        }
    }
}
