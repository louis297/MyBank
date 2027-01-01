using Microsoft.Extensions.Time.Testing;
using MyBank.Migration.Forwarding;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>
/// MG8 R20 to R22: how <c>forward</c> closes each date, what the core's own comparisons say after it, and a second start. The fixture closes a date by a run of EOD, in
/// the place of <c>bank-worker</c>, when the verb first waits for it.
/// </summary>
public sealed class ForwardClosingTests : ForwardFixture
{
    private static string Closed(BusinessDate date, string books = "agrees") => $"closed {date} books {books} interest agrees tax NZD agrees tax USD agrees";

    private Task<IReadOnlyList<string>> CloseRequests() => Rows("SELECT CONCAT(BusinessDate, ' ', RequestedBy) FROM core.BusinessDateCloseRequest ORDER BY BusinessDate");

    private async Task<string> BusinessDateOfTheCore() => (await Rows("SELECT TOP (1) CONCAT(BusinessDate, ' ', State) FROM core.BusinessDateChange ORDER BY BusinessDate DESC, ChangedAt DESC")).Single();

    private void PlanThreeDates()
    {
        Plan(First, $"deposit {SmallPackage.Used} 10.00 NZD", $"hold {SmallPackage.Used} 3.00 NZD");
        Plan(NewYear, $"withdrawal {SmallPackage.Dollars} 25.50 USD", $"deposit {SmallPackage.RoundsDown} 7.00 NZD");
        Plan(
            Last,
            $"release {SmallPackage.Used} {Reference(First, 2)}",
            $"deposit {SmallPackage.Used} 40.00 NZD dated 2027-01-01",
            $"undo {SmallPackage.RoundsDown} {Reference(NewYear, 2)}");
    }

    [Test]
    public async Task Each_date_of_the_run_is_booked_and_closed_and_the_core_compares_itself_after_each()
    {
        await TakeOn();
        PlanThreeDates();

        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(OutputLines, Is.EqualTo(new[]
        {
            $"package {WrittenPackage.NameOf(Folder)}",
            "dates 2026-12-31 2027-01-02",
            "business-date 2026-12-31",
            "booked 2026-12-31 2 0 0",
            Closed(First),
            "booked 2027-01-01 2 0 0",
            Closed(NewYear),
            "booked 2027-01-02 3 0 0",
            Closed(Last),
            "forward ended",
        }));
        Assert.That((await Postings()).Select(line => string.Join(' ', line.Split(' ').Take(4))), Is.EqualTo(new[]
        {
            "GEN-20261231-00001 2026-12-31 2026-12-31 parallel-run",
            "GEN-20270101-00001 2027-01-01 2027-01-01 parallel-run",
            "GEN-20270101-00002 2027-01-01 2027-01-01 parallel-run",
            "GEN-20270102-00002 2027-01-02 2027-01-01 parallel-run",
            "GEN-20270102-00003 2027-01-02 2027-01-01 parallel-run",
        }));
        Assert.That((await Holds()).Single(), Does.EndWith($"released: Parallel run: {Reference(Last, 1)} by parallel-run on 2027-01-02"));
        Assert.That(await CloseRequests(), Is.EqualTo(new[] { "2026-12-31 parallel-run", "2027-01-01 parallel-run", "2027-01-02 parallel-run" }));
        Assert.That(await BusinessDateOfTheCore(), Is.EqualTo("2027-01-03 open"));
        Assert.That(
            await Rows("SELECT DISTINCT CONCAT(a.AccountNumber, ' ', i.BusinessDate) FROM core.InterestAdjustment i JOIN core.Account a ON a.AccountId = i.AccountId ORDER BY 1"),
            Is.EqualTo(new[] { $"{SmallPackage.Used} 2027-01-02", $"{SmallPackage.RoundsDown} 2027-01-02" }),
            "the days between are worked out again (PE6 R9 to R12)");
        Assert.That(await Rows("SELECT COUNT(*) FROM core.InterestPayment WHERE BusinessDate = '2027-01-01'"), Is.Not.EqualTo(new[] { "0" }));

        var books = await Books.Of(Database.Core);
        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(OutputLines[2], Is.EqualTo("business-date 2027-01-03"));
        Assert.That(OutputLines[3..], Is.EqualTo(new[] { "nothing-to-book every date of the run is closed", "forward ended" }));
        Assert.That(await Books.Of(Database.Core), Is.EqualTo(books));
    }

    /// <summary>The run is killed while it waits for the close of the first date, which then comes, and between two steps of the second date.</summary>
    [Test]
    public async Task A_run_that_is_stopped_while_a_date_closes_and_in_the_middle_of_another_goes_on_from_the_business_date()
    {
        await TakeOn();
        PlanThreeDates();
        Forwarding = new ForwardSetup(core => core, (_, _) => throw new KilledException());
        Assert.That(await Forward(), Is.EqualTo(1));
        Assert.That(OutputLines[^1], Is.EqualTo("booked 2026-12-31 2 0 0"));
        Assert.That(await CloseRequests(), Has.Count.EqualTo(1));

        Around(core => new CoreOfATest(core, (number, _) => number == 4 ? throw new KilledException() : null), closes: true);
        Assert.That(await Forward(), Is.EqualTo(1));
        Assert.That(OutputLines[2..], Is.EqualTo(new[] { "business-date 2026-12-31", "booked 2026-12-31 0 2 0", Closed(First) }));

        Around(core => core, closes: true);
        Assert.That(await Forward(), Is.Zero, Error);

        Assert.That(
            OutputLines[2..],
            Is.EqualTo(new[] { "business-date 2027-01-01", "booked 2027-01-01 1 1 0", Closed(NewYear), "booked 2027-01-02 3 0 0", Closed(Last), "forward ended" }));
        Assert.That(await Postings(), Has.Count.EqualTo(5).And.Unique);
        Assert.That(await CloseRequests(), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task A_close_that_does_not_come_stops_the_run_after_ten_minutes_and_the_message_names_bank_worker()
    {
        await TakeOn();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var (started, pauses) = (clock.GetTimestamp(), new List<TimeSpan>());
        Time = clock;
        Forwarding = new ForwardSetup(
            core => core,
            (time, _) =>
            {
                pauses.Add(time);
                clock.Advance(time);
                return Task.CompletedTask;
            });

        Assert.That(await Forward(), Is.EqualTo(1));

        Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.Contains("bank-worker").And.All.Contains("fast-forward").And.All.Contains("2026-12-31"));
        Assert.That(pauses, Is.All.EqualTo(TimeSpan.FromMilliseconds(500)));
        Assert.That(clock.GetElapsedTime(started), Is.EqualTo(TimeSpan.FromSeconds(600)));
        Assert.That(await BusinessDateOfTheCore(), Is.EqualTo("2026-12-31 open"));
    }

    [Test]
    public async Task A_close_request_that_is_refused_stops_the_run()
    {
        await TakeOn();
        Around(core => new CoreOfATest(core) { OfAClose = new AnswerToAStep.Refused("notTheBusinessDate") }, closes: true);

        Assert.That(await Forward(), Is.EqualTo(1));

        Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.Contains("2026-12-31").And.All.Contains("notTheBusinessDate").And.All.Contains("fast-forward"));
        Assert.That(OutputLines[^1], Is.EqualTo("booked 2026-12-31 0 0 0"));
    }

    /// <summary>A difference is known by its date, and does not stop the run (R21).</summary>
    [Test]
    public async Task Books_that_differ_are_said_after_each_close_and_every_date_is_still_booked()
    {
        await TakeOn();
        PlanThreeDates();
        WroteWrongRows = true;
        var changed = false;
        Around(
            core => new CoreOfATest(core, (_, step) =>
            {
                if (!changed && step.Step.BookedOn == NewYear)
                {
                    changed = true;
                    Rows($"UPDATE b SET KeptBalance = KeptBalance + 1 FROM core.AccountBalance b JOIN core.Account a ON a.AccountId = b.AccountId WHERE a.AccountNumber = N'{SmallPackage.OfACompany}'").GetAwaiter().GetResult();
                }

                return null;
            }),
            closes: true);

        Assert.That(await Forward(), Is.EqualTo(3), Error);

        Assert.That(
            OutputLines.Where(line => line.StartsWith("closed ", StringComparison.Ordinal)),
            Is.EqualTo(new[] { Closed(First), Closed(NewYear, "differs"), Closed(Last, "differs") }));
        Assert.That(OutputLines[^1], Is.EqualTo("forward ended"));
        Assert.That(await Postings(), Has.Count.EqualTo(5));
    }
}
