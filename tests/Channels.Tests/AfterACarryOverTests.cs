using MyBank.Backends.Port.Domain;
using MyBank.Channels.Customers;
using MyBank.Channels.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Intake;
using MyBank.Channels.Statements;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;
using Microsoft.Extensions.Time.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;
using static MyBank.Channels.Tests.Support.TwoBackends;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R14 and R15: a feed in the backend that it goes on in: its next entries, its first check there, and its statements. Each test is on a fresh database.</summary>
public sealed class AfterACarryOverTests
{
    [Test]
    public async Task The_next_run_takes_in_what_was_booked_after_the_position_and_never_the_opening_movement()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m, -30m);
        await bank.CarriedOver();
        bank.Arriving.Account(account).Credit("N1", 5m).Debit("N2", 2m);

        Assert.That(await bank.RunInTheNext(feedId), Is.EqualTo(RunEnd.Done));

        Assert.That(
            (await Entries(bank.Store, feedId)).Select(entry => (entry.SequenceNumber, entry.SourceBackend, entry.SourceId, entry.StatementBalance.ToLogText())),
            Is.EqualTo(new[] { (1L, Left, "L1", "100.00 NZD"), (2L, Left, "L2", "70.00 NZD"), (3L, Next, "N1", "75.00 NZD"), (4L, Next, "N2", "73.00 NZD") }));
        var feed = await FeedById(bank.Store, feedId);
        Assert.That((feed.ServingLimit, feed.StopReason, feed.IntakePosition), Is.EqualTo((4L, (string?)null, "after:3")));
        var check = (await Checks(bank.Store, feedId))[^1];
        Assert.That((check.SequenceNumber, check.BackendBalance), Is.EqualTo((4L, check.StatementBalance)));
        await Invariants.Hold(bank.Store, feedId);
    }

    [Test]
    public async Task A_first_check_there_that_differs_stops_the_feed_and_what_was_served_before_is_served_until_one_agrees()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m, -30m);
        var (caller, reading) = await Given(bank, account);
        var held = await Page(reading, caller, account);
        await bank.CarriedOver();
        var next = bank.Arriving.Account(account).Credit("N1", 5m);
        next.Balance = Money.Of(74.99m, next.Currency);

        await bank.RunInTheNext(feedId);
        Assert.That((await FeedById(bank.Store, feedId)).StopReason, Is.EqualTo("balanceDiffers"));

        Assert.That(Ids(await Page(reading, caller, account)), Is.EqualTo(Ids(held)), "the entries from the first backend");
        Assert.That(await reading.Read(caller, AccountNumber.Of(account), Cursor.Write(held.After), FeedRoute.MaxLimit, CancellationToken.None), Is.EqualTo(new ReadFeedOutcome.Stopped()));

        next.Balance = null;
        Assert.That(await bank.RunInTheNext(feedId), Is.EqualTo(RunEnd.Done));
        var after = await reading.Read(caller, AccountNumber.Of(account), Cursor.Write(held.After), FeedRoute.MaxLimit, CancellationToken.None);
        Assert.That(((ReadFeedOutcome.Page)after).Of.Entries.Select(entry => (entry.SequenceNumber, entry.StatementBalance.ToLogText())), Is.EqualTo(new[] { (3L, "75.00 NZD") }));
    }

    [Test]
    public async Task Nothing_from_the_second_backend_is_served_before_a_check_there_agrees()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        var (caller, reading) = await Given(bank, account);
        await bank.CarriedOver();
        var next = bank.Arriving.Account(account).Credit("N1", 5m).Credit("N2", 5m);
        next.PageSize = 1;
        next.Override = position => position == CannedAccount.PositionAfter(2) ? new ActivityAnswer.Unreachable("away") : null;

        Assert.That(await bank.RunInTheNext(feedId), Is.EqualTo(RunEnd.Unreachable));

        var feed = await FeedById(bank.Store, feedId);
        Assert.That((feed.LastSequenceNumber, feed.ServingLimit), Is.EqualTo((2L, 1L)), "the entry is in the store, above the serving limit");
        Assert.That((await Page(reading, caller, account)).Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task The_first_check_there_ends_no_date_and_the_next_date_ends_the_one_of_the_change_with_the_entries_of_both()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m, -30m);

        // The last entry from the first backend is booked on the date of the change.
        bank.Leaving.Account(account).Credit("L3", 5m, booked: A);
        bank.Arriving.Account(account).Credit("opening-2", 5m);
        await IntakeRunTests.Run(bank.Store, bank.Leaving, feedId, businessDate: A);
        var (caller, _) = await Given(bank, account);
        var days = await StatementDays(bank.Store, feedId);
        var document = await Document(bank, caller, account, BusinessDate.Of(2026, 12, 5));
        await bank.CarriedOver();
        bank.Arriving.Account(account).Credit("N1", 10m, booked: A);

        await bank.RunInTheNext(feedId);

        Assert.That(await StatementDays(bank.Store, feedId), Has.Count.EqualTo(days.Count), "the date is still A");
        Assert.That((await FeedById(bank.Store, feedId)).NextStatementDate, Is.EqualTo(A));

        await bank.RunInTheNext(feedId, A.AddDays(1));

        var day = (await StatementDays(bank.Store, feedId)).Single(row => row.StatementDate == A);
        Assert.That(
            (day.OpeningBalance, day.AfterSequenceNumber, day.LastSequenceNumber, day.ClosingBalance.ToLogText()),
            Is.EqualTo((days[^1].ClosingBalance, days[^1].LastSequenceNumber, 4L, "85.00 NZD")), "the last entry of the one backend and the first of the other");
        Assert.That(await Document(bank, caller, account, BusinessDate.Of(2026, 12, 5)), Is.EqualTo(document), "byte for byte");
        await Invariants.Hold(bank.Store, feedId);
    }

    [Test]
    public async Task The_first_tick_in_the_second_backend_takes_its_date_as_right_and_the_bank_is_not_held()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await bank.CarriedOver();
        bank.Arriving.Account(account).Credit("N1", 1m, booked: A);

        await using var host = await WorkerHost.Start(bank.Store, bank.Arriving, interval: "00:00:05");
        await host.WaitForTicks(1);
        Assert.That(await AcceptedDates(bank.Store), Has.Count.EqualTo(1));
        bank.Arriving.BusinessDate = A.AddDays(1);
        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.WaitForTicks(2);

        Assert.That(await AcceptedDates(bank.Store), Has.Count.EqualTo(2));
        Assert.That(await BusinessDateJumps(bank.Store), Is.Empty);
        Assert.That((await StatementDays(bank.Store, feedId)).Select(day => day.StatementDate), Does.Contain(A));
    }

    /// <summary>Gives the account to a corporate customer of its own, and what reads its feed.</summary>
    private static async Task<(string Caller, FeedReading Reading)> Given(TwoBackends bank, string account)
    {
        var caller = await MadeCustomer(bank.Store);
        await new AccountGiving(Contexts(bank.Store), new FakeTimeProvider(Now)).Give(caller, account, "test", CancellationToken.None);
        return (caller, new FeedReading(Contexts(bank.Store), new ListLogger<FeedReading>()));
    }

    private static async Task<FeedPage> Page(FeedReading reading, string caller, string account)
    {
        var outcome = await reading.Read(caller, AccountNumber.Of(account), cursor: null, FeedRoute.MaxLimit, CancellationToken.None);
        Assert.That(outcome, Is.InstanceOf<ReadFeedOutcome.Page>());
        return ((ReadFeedOutcome.Page)outcome).Of;
    }

    private static IEnumerable<string> Ids(FeedPage page) => page.Entries.Select(entry => entry.EntryId);

    private static async Task<byte[]> Document(TwoBackends bank, string caller, string account, BusinessDate date)
    {
        var outcome = await new StatementReading(Contexts(bank.Store)).Read(caller, AccountNumber.Of(account), date, CancellationToken.None);
        Assert.That(outcome, Is.InstanceOf<ReadStatementOutcome.Ended>());
        return StatementDocument.Write(((ReadStatementOutcome.Ended)outcome).Of);
    }
}
