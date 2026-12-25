using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>PE3 R9: the three things that EOD asks of the close requests.</summary>
public sealed class CloseRequestsForEodTests : LedgerFixture
{
    private readonly ListLogger<CloseRequestsForEod> _log = new();

    [Test]
    public async Task The_close_that_is_asked_for_is_the_latest_date_that_a_live_request_names()
    {
        await InFastForward();
        Assert.That(await LatestAskedFor(First), Is.Null);

        await Request(First);
        await Request(Day(10));
        Assert.That(await LatestAskedFor(First), Is.EqualTo(Day(10)));

        await ForEod.EndThoseOfClosedDates(Day(11), CancellationToken.None);
        Assert.That(await LatestAskedFor(First), Is.Null, "both are done");
    }

    [Test]
    public async Task A_request_for_an_earlier_date_asks_for_no_close()
    {
        await InFastForward();
        await Request(Day(3));

        Assert.That(await LatestAskedFor(Day(3)), Is.EqualTo(Day(3)));
        Assert.That(await LatestAskedFor(Day(4)), Is.Null);
    }

    [Test]
    public async Task The_requests_of_closed_dates_are_done_and_no_other()
    {
        await InFastForward();
        await Request(Day(1));
        await ForEod.Refuse(Day(1), CancellationToken.None);
        await Request(Day(2));
        await Request(Day(4));
        await Request(Day(5));
        Clock.Advance(TimeSpan.FromMinutes(1));
        var ended = Clock.GetUtcNow();

        await ForEod.EndThoseOfClosedDates(Day(5), CancellationToken.None);

        Clock.Advance(TimeSpan.FromMinutes(1));
        await ForEod.EndThoseOfClosedDates(Day(5), CancellationToken.None);
        Assert.That((await Requests()).Select(row => (row.BusinessDate, row.State, row.RefusalReason, row.EndedAt)), Is.EqualTo(new[]
        {
            (Day(1), CloseRequestState.Refused, (CloseRefusalReason?)CloseRefusalReason.NotDue, (DateTimeOffset?)Afternoon),
            (Day(2), CloseRequestState.Done, null, ended),
            (Day(4), CloseRequestState.Done, null, ended),
            (Day(5), CloseRequestState.Requested, null, null),
        }));
    }

    [Test]
    public async Task A_request_is_refused_once_with_its_reason_and_no_other_is()
    {
        await InFastForward();
        await Request(Day(1));
        await Request(Day(2));

        await ForEod.Refuse(Day(1), CancellationToken.None);
        await ForEod.Refuse(Day(1), CancellationToken.None);
        await ForEod.Refuse(Day(3), CancellationToken.None);

        Assert.That((await Requests()).Select(row => (row.BusinessDate, row.State, row.RefusalReason, row.EndedAt)), Is.EqualTo(new[]
        {
            (Day(1), CloseRequestState.Refused, (CloseRefusalReason?)CloseRefusalReason.NotDue, (DateTimeOffset?)Afternoon),
            (Day(2), CloseRequestState.Requested, null, null),
        }));
        Assert.That(_log.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Refused the request to close the business date 2027-03-01: notDue."),
        }));
    }

    [Test]
    public async Task None_of_the_three_waits_for_the_business_date_lock()
    {
        await InFastForward();
        await Request(Day(1));
        await Request(Day(2));
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");

        Assert.That(await LatestAskedFor(Day(1)), Is.EqualTo(Day(2)));
        await ForEod.EndThoseOfClosedDates(Day(2), CancellationToken.None);
        await ForEod.Refuse(Day(2), CancellationToken.None);

        Assert.That((await Requests()).Select(row => row.State), Is.EqualTo(new[] { CloseRequestState.Done, CloseRequestState.Refused }));
    }

    private CloseRequestsForEod ForEod => new(LedgerStore.Contexts(Database.Core, Short), Clock, _log);

    private Task<BusinessDate?> LatestAskedFor(BusinessDate from) => ForEod.LatestAskedFor(from, CancellationToken.None);
}
