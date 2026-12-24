using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL1 R18, R19 and R22: asking for the close of a business date, and reading one.</summary>
public sealed class CloseRequestTests : LedgerFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);

    [Test]
    public async Task A_request_is_recorded_once_and_closes_nothing()
    {
        await InFastForward();

        Assert.That(await Request(First), Is.EqualTo(new RequestCloseOutcome.Recorded()));

        Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Request(First), Is.EqualTo(new RequestCloseOutcome.AlreadyRequested()));
        Assert.That(await Requesting().Request(First, "another", CancellationToken.None), Is.EqualTo(new RequestCloseOutcome.AlreadyRequested()));

        var row = (await Requests()).Single();
        Assert.That(
            (row.BusinessDate, row.RequestedBy, row.RequestedAt, row.State, row.RefusalReason, row.EndedAt),
            Is.EqualTo((First, "local", Afternoon, CloseRequestState.Requested, (CloseRefusalReason?)null, (DateTimeOffset?)null)));
        Assert.That((await Picture()).Current!.State, Is.EqualTo(BusinessDateState.Open));
        Assert.That(RequestLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Recorded the request of local to close the business date 2027-03-01."),
        }));
    }

    [Test]
    public async Task A_request_for_a_date_that_is_not_the_business_date_records_nothing()
    {
        await InFastForward();

        Assert.That(await Request(First.AddDays(-1)), Is.EqualTo(new RequestCloseOutcome.AlreadyClosed()));
        Assert.That(await Request(Second), Is.EqualTo(new RequestCloseOutcome.NotTheBusinessDate(First)));

        Assert.That(await Requests(), Is.Empty);
    }

    [Test]
    public async Task A_core_that_was_never_started_records_no_request()
    {
        await Empty();

        Assert.That(await Request(First), Is.EqualTo(new RequestCloseOutcome.NoBusinessDate()));

        Assert.That(await Requests(), Is.Empty);
    }

    [Test]
    public async Task A_request_is_recorded_for_a_date_that_is_closing()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await Request(First), Is.EqualTo(new RequestCloseOutcome.Recorded()));
    }

    [Test]
    public async Task A_request_is_recorded_on_the_real_calendar_before_the_date_is_due_and_after()
    {
        await OnTheRealCalendar();
        Assert.That(await Request(First), Is.EqualTo(new RequestCloseOutcome.Recorded()));

        // The clock stands on the third day now, so the second date is due.
        Clock.Advance(TimeSpan.FromDays(2));
        await Close(First);
        Assert.That((await Picture()).NotTakingBusiness, Is.EqualTo(NotTakingBusinessReason.Due));
        Assert.That(await Request(Second), Is.EqualTo(new RequestCloseOutcome.Recorded()));
    }

    [Test]
    public async Task Of_two_requests_at_once_one_is_recorded()
    {
        await InFastForward();

        var outcomes = await Task.WhenAll(Request(First), Request(First));

        Assert.That(outcomes, Is.EquivalentTo(new RequestCloseOutcome[] { new RequestCloseOutcome.Recorded(), new RequestCloseOutcome.AlreadyRequested() }));
        Assert.That(await Requests(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task While_another_holds_the_lock_a_request_is_to_be_tried_again_later()
    {
        await InFastForward();
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");

        Assert.That(await Requesting(Short).Request(First, "local", CancellationToken.None), Is.EqualTo(new RequestCloseOutcome.TryAgainLater()));

        Assert.That(await Requests(), Is.Empty);
    }

    [Test]
    public async Task A_read_tells_of_a_date_that_the_core_has_or_has_had()
    {
        await InFastForward();
        Assert.That(await Read(First), Is.EqualTo(new BusinessDateReport(First, BusinessDateState.Open, Afternoon, null, null, null)));

        await Request(First);
        var request = new CloseRequestReport("local", Afternoon, CloseRequestState.Requested, null, null);
        Assert.That(await Read(First), Is.EqualTo(new BusinessDateReport(First, BusinessDateState.Open, Afternoon, null, null, request)));

        Clock.Advance(TimeSpan.FromMinutes(1));
        var started = Clock.GetUtcNow();
        await Closing().Start(First, CancellationToken.None);
        Assert.That(await Read(First), Is.EqualTo(new BusinessDateReport(First, BusinessDateState.Closing, Afternoon, started, null, request)));

        Clock.Advance(TimeSpan.FromMinutes(1));
        var finished = Clock.GetUtcNow();
        await Close(First);
        Assert.That(await Read(First), Is.EqualTo(new BusinessDateReport(First, BusinessDateState.Closed, Afternoon, started, finished, request)));
        Assert.That(await Read(Second), Is.EqualTo(new BusinessDateReport(Second, BusinessDateState.Open, finished, null, null, null)));

        Assert.That(await Read(BusinessDate.Of(2027, 3, 9)), Is.Null);
        Assert.That(await Read(First.AddDays(-1)), Is.Null);
    }

    [Test]
    public async Task A_core_that_was_never_started_knows_no_date()
    {
        await Empty();

        Assert.That(await Read(First), Is.Null);
    }

    private Task<BusinessDateReport?> Read(BusinessDate date) => Reading.Read(date, CancellationToken.None);
}
