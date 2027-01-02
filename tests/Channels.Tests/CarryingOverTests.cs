using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.CarryingOver;
using MyBank.Channels.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using static MyBank.Channels.Tests.Support.StoreFixture;
using static MyBank.Channels.Tests.Support.TwoBackends;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R6, R7, R11 and R12: the carry-over, all of the feeds or none. Each test is on a fresh database.</summary>
public sealed class CarryingOverTests
{
    [Test]
    public async Task Each_feed_gets_a_record_the_new_backend_and_the_position_there_and_nothing_else_changes()
    {
        await using var bank = await Start();
        var (_, first) = await bank.Feed("NZD", 100m, -30m);
        var (_, second) = await bank.Feed("USD", 81250m);
        var (_, third) = await bank.Feed("NZD");
        var feeds = new List<FeedRecord>();
        foreach (var feedId in new[] { first, second, third })
        {
            feeds.Add(await FeedById(bank.Store, feedId));
        }

        var before = await OtherTables(bank);

        var done = await bank.CarriedOver();

        Assert.That(done.Feeds.Select(feed => (feed.FeedId, feed.PositionGiven?.Text)), Is.EqualTo(new[] { (first, "after:1"), (second, "after:1"), (third, (string?)null) }));
        Assert.That((done.ArrivingSideChecked, done.IsReady, done.BackendDate), Is.EqualTo((true, true, (BusinessDate?)A)));
        Assert.That(
            (await bank.Records()).Select(record => (
                record.FeedId, record.FromBackend, record.ToBackend, record.AtSequenceNumber, record.StatementBalance.ToLogText(), record.PositionLeft, record.PositionGiven, record.BusinessDate,
                record.CarriedOverAt, record.CarriedOverBy)),
            Is.EqualTo(new (int, string, string, long, string, string?, string?, BusinessDate, DateTimeOffset, string)[]
            {
                (first, Left, Next, 2, "70.00 NZD", "after:2", "after:1", A, CarriedOverAt, "ana"),
                (second, Left, Next, 1, "81250.00 USD", "after:1", "after:1", A, CarriedOverAt, "ana"),
                (third, Left, Next, 0, "0.00 NZD", null, null, A, CarriedOverAt, "ana"),
            }));
        foreach (var (was, position) in feeds.Zip(new[] { "after:1", "after:1", null }))
        {
            (was.Backend, was.IntakePosition) = (Next, position);
            Assert.That(All(await FeedById(bank.Store, was.FeedId)), Is.EqualTo(All(was)));
        }

        Assert.That(await OtherTables(bank), Is.EqualTo(before), "no entry, check, statement day, accepted date or customer");
    }

    private static IEnumerable<TestCaseData> InTheWay()
    {
        yield return Case("stopped", (bank, _, feedId) => Change(bank, feedId, set => set.SetProperty(feed => feed.StoppedSince, Now).SetProperty(feed => feed.StopReason, "balanceDiffers")));
        yield return Case("notChecked", (bank, _, feedId) => Change(bank, feedId, set => set.SetProperty(feed => feed.LastSequenceNumber, feed => feed.LastSequenceNumber + 1)));
        yield return Case("checkedOnAnotherDate", (bank, _, feedId) => IntakeRunTests.Run(bank.Store, bank.Leaving, feedId, businessDate: A.AddDays(-1)));
        yield return Case("unknownAccount", (bank, account, _) => With(() => bank.Arriving.Account(account).Unknown = true));
        yield return Case("backendUnreachable", (bank, account, _) => With(() => bank.Arriving.Account(account).Unreachable = "away"));
        yield return Case("currencyDiffers", (bank, account, _) => With(() => bank.Arriving.Account(account).Balance = Money.Of(100m, Currency.FromCode("USD"))));
        yield return Case("balanceDiffers", (bank, account, _) => With(() => bank.Arriving.Account(account).Credit("2", 0.01m)));
        yield return Case("leftBefore", (bank, _, feedId) => Recorded(bank, feedId, from: Next, to: Left));
        yield return Case("held", (bank, _, _) => bank.Hold(A.AddDays(30)), ofTheBank: true);
        yield return Case("waitingWork", (bank, account, _) => bank.Payments.LeftWaiting(account), ofTheBank: true);
        yield return Case("businessDateDiffers", (bank, _, _) => With(() => bank.Arriving.BusinessDate = A.AddDays(1)), ofTheBank: true);
        yield return Case("backendUnreachable", (bank, _, _) => With(() => bank.Arriving.BusinessDateUnreachable = "away"), ofTheBank: true);

        static TestCaseData Case(string word, Func<TwoBackends, string, int, Task> arrange, bool ofTheBank = false) =>
            new TestCaseData(word, arrange, ofTheBank).SetName($"Refused for both feeds when {(ofTheBank ? "the bank" : "one feed")} has the reason {word}");

        static Task With(Action change)
        {
            change();
            return Task.CompletedTask;
        }
    }

    [TestCaseSource(nameof(InTheWay))]
    public async Task One_reason_refuses_the_whole_and_nothing_is_written(string word, Func<TwoBackends, string, int, Task> arrange, bool ofTheBank)
    {
        await using var bank = await Start();
        var (_, ready) = await bank.Feed("NZD", 100m);
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await arrange(bank, account, feedId);
        var before = await EveryRow(bank.Store);

        var found = Refused(await bank.CarryOver());

        Assert.That(found.Reasons.Select(Word), Is.EqualTo(ofTheBank ? new[] { word } : []));
        Assert.That(found.Feeds.Select(feed => (feed.FeedId, string.Join(' ', feed.Reasons.Select(Word)))), Is.EqualTo(new[] { (ready, string.Empty), (feedId, ofTheBank ? string.Empty : word) }));
        Assert.That(await EveryRow(bank.Store), Is.EqualTo(before));
        var told = bank.Log.Entries.Single();
        Assert.That((told.Level, told.Message), Is.EqualTo((LogLevel.Warning, told.Message)));
        Assert.That(told.Message, Does.Contain(word).And.Not.Contain(account), "R23: the words of the reasons, and no account number");
    }

    [Test]
    public async Task With_several_reasons_at_once_the_answer_has_every_one()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await Change(bank, feedId, set => set.SetProperty(feed => feed.StoppedSince, Now).SetProperty(feed => feed.StopReason, "balanceDiffers"));
        bank.Arriving.Account(account).Credit("2", 1m);
        bank.Arriving.BusinessDate = A.AddDays(1);
        await bank.Hold(A.AddDays(30));

        var found = Refused(await bank.CarryOver());

        Assert.That(found.Reasons, Is.EqualTo(new[] { CarryOverReason.Held, CarryOverReason.BusinessDateDiffers }));
        Assert.That(found.Feeds.Single().Reasons, Is.EqualTo(new[] { CarryOverReason.Stopped, CarryOverReason.BalanceDiffers }));
    }

    [Test]
    public async Task What_is_not_to_be_carried_over_is_told_apart_and_nothing_is_written()
    {
        await using var bank = await Start();
        Assert.That(await bank.CarryOver(), Is.EqualTo(new CarryOverOutcome.NothingToCarryOver()), "no feed");
        var (_, feedId) = await bank.Feed("NZD", 100m);
        var before = await EveryRow(bank.Store);

        Assert.That(await bank.Over(new IntakeBackend(bank.Leaving, bank.Leaving)).CarryOver(Left, Next, "ana", CancellationToken.None), Is.EqualTo(new CarryOverOutcome.NotThisBackend()));
        Assert.That(await bank.Over(backend: null).CarryOver(Left, Next, "ana", CancellationToken.None), Is.EqualTo(new CarryOverOutcome.NotThisBackend()), "a host with no backend");
        Assert.That(await bank.CarryOver(Next, Next), Is.EqualTo(new CarryOverOutcome.NotTwoBackends()));
        Assert.That(await bank.CarryOver("Canned"), Is.EqualTo(new CarryOverOutcome.NotTwoBackends()));
        Assert.That(await bank.CarryOver("other"), Is.EqualTo(new CarryOverOutcome.ThirdBackend()), "the feed is in neither of the two");
        Assert.That(await EveryRow(bank.Store), Is.EqualTo(before));

        await PutIn(bank.Store, feedId, Next);
        Assert.That(await bank.CarryOver(), Is.EqualTo(new CarryOverOutcome.NothingToCarryOver()), "a feed that was never in the one that is left");
        Assert.That(await bank.Records(), Is.Empty);
    }

    [Test]
    public async Task A_repeat_is_answered_already_carried_over_and_writes_nothing()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await bank.CarriedOver();
        bank.Arriving.Account(account).Credit("2", 1m);
        await bank.RunInTheNext(feedId);
        var before = await EveryRow(bank.Store);

        var outcome = await bank.CarryOver();

        Assert.That(outcome, Is.InstanceOf<CarryOverOutcome.AlreadyCarriedOver>());
        var feed = ((CarryOverOutcome.AlreadyCarriedOver)outcome).Feeds.Single();
        Assert.That((feed.FeedId, feed.LastSequenceNumber, feed.LastStatementBalance.ToLogText(), feed.PositionGiven?.Text), Is.EqualTo((feedId, 1L, "100.00 NZD", "after:1")), "as the record has it");
        Assert.That(await EveryRow(bank.Store), Is.EqualTo(before));
    }

    [Test]
    public async Task Of_two_requests_at_once_one_carries_over_and_each_record_is_there_once()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        await bank.Feed("USD", 50m);

        // Both have read the store before either writes.
        var both = new CountdownEvent(2);
        bank.Arriving.Account(account).Before = _ => Task.Run(() =>
        {
            both.Signal();
            both.Wait(TimeSpan.FromSeconds(10));
        });

        var outcomes = await Task.WhenAll(bank.CarryOver(), bank.CarryOver());

        Assert.That(outcomes.Count(outcome => outcome is CarryOverOutcome.CarriedOver), Is.EqualTo(1));
        Assert.That(Refused(outcomes.Single(outcome => outcome is not CarryOverOutcome.CarriedOver)).Reasons, Is.EqualTo(new[] { CarryOverReason.MovedMeanwhile }));
        Assert.That(await bank.Records(), Has.Count.EqualTo(2));
        bank.Arriving.Account(account).Before = null;
        Assert.That(await bank.CarryOver(), Is.InstanceOf<CarryOverOutcome.AlreadyCarriedOver>());
    }

    private static IEnumerable<TestCaseData> Meanwhile()
    {
        yield return Case("gets an entry", async (bank, account, feedId) =>
        {
            bank.Leaving.Account(account).Credit("L2", 1m);
            await IntakeRunTests.Run(bank.Store, bank.Leaving, feedId, businessDate: A);
        });
        yield return Case("gets another check", (bank, _, feedId) => IntakeRunTests.Run(bank.Store, bank.Leaving, feedId, businessDate: A));
        yield return Case("is stopped", (bank, _, feedId) => Change(bank, feedId, set => set.SetProperty(feed => feed.StoppedSince, Now).SetProperty(feed => feed.StopReason, "balanceDiffers")));
        yield return Case("goes on elsewhere", (bank, _, feedId) => PutIn(bank.Store, feedId, "other"));
        yield return Case("gets another position", (bank, _, feedId) => Change(bank, feedId, set => set.SetProperty(feed => feed.IntakePosition, "after:9")));
        yield return Case("is joined by another", async (bank, _, _) => await PutIn(bank.Store, (await StartedFeed(bank.Store)).FeedId, Left));
        yield return Case("stays and the bank is held", (bank, _, _) => bank.Hold(A.AddDays(30)));
        yield return Case("stays and the bank accepts a date", (bank, _, _) => bank.Accept(A.AddDays(1)));

        static TestCaseData Case(string what, Func<TwoBackends, string, int, Task> moves) => new TestCaseData(moves).SetName($"Refused when a feed {what} between the read and the write");
    }

    [TestCaseSource(nameof(Meanwhile))]
    public async Task What_moved_between_the_read_and_the_write_refuses_the_whole(Func<TwoBackends, string, int, Task> moves)
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        var (last, _) = await bank.Feed("NZD", 100m);
        IReadOnlyList<string>? moved = null;
        bank.Arriving.Account(last).Before = async _ =>
        {
            await moves(bank, account, feedId);
            moved = await EveryRow(bank.Store);
        };

        var found = Refused(await bank.CarryOver());

        Assert.That(moved, Is.Not.Null, "the store moved after it was read");
        Assert.That(found.Reasons, Is.EqualTo(new[] { CarryOverReason.MovedMeanwhile }));
        Assert.That(found.Feeds.Select(feed => feed.Reasons), Has.All.Empty);
        Assert.That(await EveryRow(bank.Store), Is.EqualTo(moved));
    }

    [Test]
    public async Task A_row_that_another_holds_is_try_again_later_and_nothing_is_written()
    {
        await using var bank = await Start();
        var (_, feedId) = await bank.Feed("NZD", 100m);
        await using var other = new SqlConnection(bank.Store);
        await other.OpenAsync();
        await using var transaction = (SqlTransaction)await other.BeginTransactionAsync();
        await using var hold = new SqlCommand($"SELECT FeedId FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {feedId}", other, transaction);
        await hold.ExecuteScalarAsync();

        var outcome = await bank.Over(new IntakeBackend(bank.Arriving, bank.Arriving), lockTimeout: TimeSpan.FromMilliseconds(100)).CarryOver(Left, Next, "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new CarryOverOutcome.TryAgainLater()));
        await transaction.RollbackAsync();
        Assert.That(await bank.Records(), Is.Empty);
    }

    [Test]
    public async Task A_withdrawn_feed_and_one_with_no_backend_stay_as_they_are_and_do_not_stand_in_the_way()
    {
        await using var bank = await Start();
        var (_, feedId) = await bank.Feed("NZD", 100m);
        var (withdrawn, withdrawnId) = await StartedFeed(bank.Store);
        await PutIn(bank.Store, withdrawnId, Left);
        await Withdrawn(bank.Store, withdrawn);
        var (_, withNone) = await StartedFeed(bank.Store);

        await bank.CarriedOver();

        Assert.That((await bank.Records()).Select(record => record.FeedId), Is.EqualTo(new[] { feedId }));
        Assert.That(((await FeedById(bank.Store, withdrawnId)).Backend, (await FeedById(bank.Store, withNone)).Backend), Is.EqualTo((Left, (string?)null)));
    }

    /// <summary>R6: a carry-over is not undone by a second one, also when nothing was booked since.</summary>
    [Test]
    public async Task A_feed_that_was_carried_over_is_refused_the_way_back()
    {
        await using var bank = await Start();
        var (_, feedId) = await bank.Feed("NZD", 100m);
        await bank.CarriedOver();
        await bank.RunInTheNext(feedId);
        bank.Leaving.BusinessDate = A;

        var found = Refused(await bank.Over(new IntakeBackend(bank.Leaving, bank.Leaving)).CarryOver(Next, Left, "ana", CancellationToken.None));

        Assert.That(found.Feeds.Single().Reasons, Is.EqualTo(new[] { CarryOverReason.LeftBefore }));
        Assert.That((await FeedById(bank.Store, feedId)).Backend, Is.EqualTo(Next));
        Assert.That(await bank.Records(), Has.Count.EqualTo(1));
    }

    /// <summary>R12: a host of the backend that is left still runs.</summary>
    [Test]
    public async Task A_page_that_a_run_of_the_first_backend_read_before_is_not_taken_in_after()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        var left = bank.Leaving.Account(account).Credit("L2", 1m);
        left.Before = async _ => await bank.CarriedOver();

        Assert.That(await IntakeRunTests.Run(bank.Store, bank.Leaving, feedId, businessDate: A), Is.EqualTo(RunEnd.InAnotherBackend));

        Assert.That(await Entries(bank.Store, feedId), Has.Count.EqualTo(1));
        Assert.That((await FeedById(bank.Store, feedId)).IntakePosition, Is.EqualTo("after:1"));
    }

    [Test]
    public async Task A_port_that_throws_is_a_fault_and_nothing_is_written()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        var before = await EveryRow(bank.Store);
        bank.Arriving.Account(account).Throws = new InvalidOperationException("broken adapter");

        Assert.That(async () => await bank.CarryOver(), Throws.InvalidOperationException.With.Message.EqualTo("broken adapter"));

        Assert.That(await EveryRow(bank.Store), Is.EqualTo(before));
    }

    /// <summary>R23.</summary>
    [Test]
    public async Task What_was_carried_over_is_logged_once_with_both_backends_the_number_the_date_and_who_asked()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        await bank.Feed("USD", 100m);

        await bank.CarriedOver();

        var told = bank.Log.Entries.Single();
        Assert.That(told.Level, Is.EqualTo(LogLevel.Information));
        Assert.That(told.Message, Does.Contain(" 2 ").And.Contain(Left).And.Contain(Next).And.Contain("2026-12-08").And.Contain("ana").And.Not.Contain(account));
    }

    /// <summary>Every table of the module schema but the two that a carry-over writes to (R26).</summary>
    private static async Task<IReadOnlyList<string>> OtherTables(TwoBackends bank) =>
        [.. (await EveryRow(bank.Store)).Where(table => !table.StartsWith("Feed:", StringComparison.Ordinal) && !table.StartsWith("FeedCarryOver:", StringComparison.Ordinal))];

    private static CarryOver Refused(CarryOverOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<CarryOverOutcome.Refused>());
        return ((CarryOverOutcome.Refused)outcome).Found;
    }

    private static string Word(CarryOverReason reason) => char.ToLowerInvariant(reason.ToString()[0]) + reason.ToString()[1..];

    /// <summary>Writes the record of a carry-over that was made before.</summary>
    private static async Task Recorded(TwoBackends bank, int feedId, string from, string to)
    {
        await using var context = Contexts(bank.Store).Create();
        context.FeedCarryOvers.Add(new FeedCarryOverRecord
        {
            FeedId = feedId, FromBackend = from, ToBackend = to, AtSequenceNumber = 0, Currency = Currency.FromCode("NZD"), StatementBalance = Money.Zero(Currency.FromCode("NZD")),
            BusinessDate = A.AddDays(-9), CarriedOverAt = Now.AddDays(-9), CarriedOverBy = "ana",
        });
        await context.SaveChangesAsync();
    }

    private static async Task Change(TwoBackends bank, int feedId, Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<FeedRecord>> set)
    {
        await using var context = Contexts(bank.Store).Create();
        Assert.That(await context.Feeds.Where(feed => feed.FeedId == feedId).ExecuteUpdateAsync(set), Is.EqualTo(1));
    }
}
