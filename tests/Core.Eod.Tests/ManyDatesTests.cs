using MyBank.Core.Accounts.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R17: one tick that closes many dates, by one request in fast-forward, and as catch-up on the real calendar.</summary>
public sealed class ManyDatesTests : EodFixture
{
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task One_request_closes_every_date_up_to_the_one_that_it_names()
    {
        await InFastForward();
        await Request(Day(10));
        var counting = new CountingStep();

        await Tick(counting);

        Assert.That(await Stands(), Is.EqualTo((Day(11), BusinessDateState.Open)));
        Assert.That(counting.Runs, Is.EqualTo(Enumerable.Range(1, 10).Select(Day)));
        Assert.That((await Recorded()).Select(row => (row.Date, row.Counted)), Is.EqualTo(Enumerable.Range(1, 10).Select(day => (Day(day), (long?)7))));
        Assert.That((await Requests()).Single().State, Is.EqualTo(CloseRequestState.Done));
        Assert.That(Meter.Closed, Is.EqualTo(10));

        Assert.That((await Reading.Read(Day(10), CancellationToken.None))!.CloseRequest!.State, Is.EqualTo(CloseRequestState.Done));
        Assert.That((await Reading.Read(Day(5), CancellationToken.None))!.CloseRequest, Is.Null, "a date that closed on the way");
    }

    [Test]
    public async Task Of_two_requests_the_later_one_says_how_far_and_then_nothing_is_left_to_do()
    {
        await InFastForward();
        await Request(Day(3));
        await Request(Day(5));

        await Tick();

        Assert.That(await Stands(), Is.EqualTo((Day(6), BusinessDateState.Open)));
        Assert.That((await Requests()).Select(row => row.State), Is.All.EqualTo(CloseRequestState.Done));

        await Tick();
        Assert.That(await Stands(), Is.EqualTo((Day(6), BusinessDateState.Open)));
    }

    [Test]
    public async Task A_run_that_stops_on_the_way_keeps_the_request_and_the_next_tick_goes_on()
    {
        await InFastForward("NZD");
        await Request(Day(4));
        var posting = await Posting();
        posting.ThrowsBefore = date => date == Day(2) ? 3 : null;

        await Tick(posting);
        await IsClosing(Day(2));
        Assert.That((await Requests()).Single().State, Is.EqualTo(CloseRequestState.Requested));

        posting.ThrowsBefore = _ => null;
        await Tick(posting);
        Assert.That(await Stands(), Is.EqualTo((Day(5), BusinessDateState.Open)));
        Assert.That((await Requests()).Single().State, Is.EqualTo(CloseRequestState.Done));
        Assert.That(await LinesAgainst(posting.Debited), Is.EqualTo(12));
    }

    [Test]
    public async Task Catch_up_makes_one_run_with_its_own_steps_for_each_missed_date()
    {
        await OnTheRealCalendar("NZD");
        var (counting, posting) = (new CountingStep(), await Posting());
        Clock.SetUtcNow(DueAt.AddDays(4).AddHours(1));

        await Tick(counting, posting);

        Assert.That(await Stands(), Is.EqualTo((Day(6), BusinessDateState.Open)));
        var dates = Enumerable.Range(1, 5).Select(Day).ToList();
        Assert.That((await Recorded()).Select(row => (row.Date, row.Step, row.Counted)), Is.EqualTo(dates.SelectMany(date => new[] { (date, "count", (long?)7), (date, "post", 3) })));
        Assert.That(counting.Runs, Is.EqualTo(dates));
        Assert.That(posting.Runs, Is.EqualTo(dates));
        foreach (var date in dates)
        {
            Assert.That(await PostedFor(date), Is.EqualTo(new BusinessDate?[] { date, date, date }));
        }
    }

    [Test]
    public async Task Catch_up_that_stops_at_a_date_goes_on_there_and_books_nothing_twice()
    {
        await OnTheRealCalendar("NZD");
        var (counting, posting) = (new CountingStep(), await Posting());
        posting.ThrowsBefore = date => date == Day(3) ? 2 : null;
        Clock.SetUtcNow(DueAt.AddDays(4).AddHours(1));

        await Tick(counting, posting);
        await IsClosing(Day(3));

        Clock.Advance(TimeSpan.FromDays(1));
        posting.ThrowsBefore = _ => null;
        await Tick(counting, posting);

        Assert.That(await Stands(), Is.EqualTo((Day(7), BusinessDateState.Open)));
        Assert.That(counting.Runs, Is.EqualTo(Enumerable.Range(1, 6).Select(Day)));
        Assert.That(await PostedFor(Day(3)), Is.EqualTo(new BusinessDate?[] { Day(3), Day(3), Day(3) }));
        Assert.That(await LinesAgainst(posting.Debited), Is.EqualTo(18));
    }

    [Test]
    public async Task One_request_closes_a_year()
    {
        await InFastForward("NZD");
        await Database.OpenAccountWith(Money.Of(500m, Nzd), clock: Clock);
        await Request(BusinessDate.Of(2028, 2, 29));

        await Tick(OfTheHosts());

        Assert.That(await Stands(), Is.EqualTo((BusinessDate.Of(2028, 3, 1), BusinessDateState.Open)));
        Assert.That(Meter.Closed, Is.EqualTo(366));
        var dates = Enumerable.Range(1, 366).Select(Day).ToList();
        Assert.That(
            (await Recorded()).Select(row => (row.Date, row.Step, row.Counted)),
            Is.EqualTo(dates.SelectMany(_ => ThreeSteps(), (date, step) => (date, step.Step, step.Counted))));
        Assert.That((await ProofRuns()).Select(proof => (proof.RunOn, proof.RunBy, proof.Books)), Is.EqualTo(dates.Select(date => (date, "eod", ProvedBooks.Agree))));
    }

    private Task Tick(params IEodStep[] steps) => Eod(null, steps).Run(CancellationToken.None, CancellationToken.None);
}
