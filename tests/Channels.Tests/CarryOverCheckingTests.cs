using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.CarryingOver;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using static MyBank.Channels.Tests.Support.StoreFixture;
using static MyBank.Channels.Tests.Support.TwoBackends;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R7 to R10, R13 and R16: the check of a carry-over. It changes nothing, which each test holds. Each is on a fresh database.</summary>
public sealed class CarryOverCheckingTests
{
    [Test]
    public async Task Feeds_that_agreed_and_have_the_same_balance_in_the_next_backend_are_ready_with_the_position_that_each_is_given()
    {
        await using var bank = await Start();
        var (nzd, first) = await bank.Feed("NZD", 100m, -30m, 50m);
        var (usd, second) = await bank.Feed("USD", 81250m);
        var (empty, third) = await bank.Feed("NZD");

        var found = Ready(await Checked(bank));

        Assert.That((found.ArrivingSideChecked, found.Accepted, found.BackendDate, found.Waiting), Is.EqualTo((true, (BusinessDate?)A, (BusinessDate?)A, new WaitingNumbers(0, 0, 0))));
        Assert.That(found.Reasons, Is.Empty);
        Assert.That(found.Feeds.Select(Text), Is.EqualTo(new[]
        {
            $"{first} {nzd} 3 120.00 NZD 120.00 NZD after:1",
            $"{second} {usd} 1 81250.00 USD 81250.00 USD after:1",
            $"{third} {empty} 0 0.00 NZD 0.00 NZD none",
        }));
    }

    [Test]
    public async Task An_account_with_several_pages_in_the_next_backend_is_read_to_its_last()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        var next = bank.Arriving.Account(account);
        next.Credit("2", 20m).Debit("3", 20m).Credit("4", 1m).Debit("5", 1m);
        next.PageSize = 2;

        Assert.That(Ready(await Checked(bank)).Feeds.Single().PositionGiven, Is.EqualTo(CannedAccount.PositionAfter(5)));
        Assert.That(next.Calls, Is.EqualTo(3));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_host_whose_backend_is_another_looks_at_the_side_that_is_left_alone_and_asks_no_backend(bool withABackend)
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        bank.Arriving.Account(account).Unknown = true;
        var calls = bank.Leaving.Account(account).Calls;

        var found = Ready(await Checked(bank, onTheNext: false, withABackend));

        Assert.That((found.ArrivingSideChecked, found.BackendDate), Is.EqualTo((false, (BusinessDate?)null)));
        Assert.That((found.Feeds.Single().BackendBalance, found.Feeds.Single().PositionGiven), Is.EqualTo(((Money?)null, (IntakePosition?)null)));
        Assert.That((bank.Leaving.Account(account).Calls, bank.Leaving.BusinessDateCalls), Is.EqualTo((calls, 0)));
        Assert.That((bank.Arriving.Calls(), bank.Arriving.BusinessDateCalls), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task A_feed_that_is_not_ready_to_leave_is_named_with_its_reason_beside_one_that_is()
    {
        await using var bank = await Start();
        var (_, ready) = await bank.Feed("NZD", 100m);
        var (_, stopped) = await bank.Feed("NZD", 100m);
        await Change(bank, stopped, set => set.SetProperty(feed => feed.StoppedSince, Now).SetProperty(feed => feed.StopReason, "balanceDiffers"));

        // A run appended an entry and ended before its check.
        var (behind, notChecked) = await bank.Feed("NZD", 100m);
        var left = bank.Leaving.Account(behind);
        left.Credit("L2", 1m).Credit("L3", 1m);
        left.PageSize = 1;
        left.Override = position => position == CannedAccount.PositionAfter(2) ? new ActivityAnswer.Unreachable("away") : null;
        await IntakeRunTests.Run(bank.Store, bank.Leaving, notChecked, businessDate: A);
        bank.Arriving.Account(behind).Credit("2", 1m);

        // Its latest check was made with no date.
        var (_, otherDate) = await bank.Feed("NZD", 100m);
        await IntakeRunTests.Run(bank.Store, bank.Leaving, otherDate, businessDate: null);

        var found = NotReady(await Checked(bank));

        Assert.That(found.Reasons, Is.Empty, "nothing stands in the way of the bank");
        Assert.That(found.Feeds.Select(feed => (feed.FeedId, string.Join(' ', feed.Reasons))), Is.EqualTo(new[]
        {
            (ready, string.Empty), (stopped, "Stopped"), (notChecked, "NotChecked"), (otherDate, "CheckedOnAnotherDate"),
        }));
    }

    [Test]
    public async Task A_feed_that_cannot_go_on_is_named_with_its_reason_and_given_no_position()
    {
        await using var bank = await Start();
        var (unknown, unknownId) = await bank.Feed("NZD", 100m);
        bank.Arriving.Account(unknown).Unknown = true;
        var (away, awayId) = await bank.Feed("NZD", 100m);
        bank.Arriving.Account(away).Unreachable = "away";
        var (currency, currencyId) = await bank.Feed("NZD", 100m);
        bank.Arriving.Account(currency).Balance = Money.Of(100m, Currency.FromCode("USD"));
        var (balance, balanceId) = await bank.Feed("NZD", 100m);
        bank.Arriving.Account(balance).Credit("2", 0.01m);

        var found = NotReady(await Checked(bank));

        Assert.That(
            found.Feeds.Select(feed => (feed.FeedId, string.Join(' ', feed.Reasons), feed.BackendBalance?.ToLogText(), feed.PositionGiven)),
            Is.EqualTo(new (int, string, string?, IntakePosition?)[]
            {
                (unknownId, "UnknownAccount", null, null),
                (awayId, "BackendUnreachable", null, null),
                (currencyId, "CurrencyDiffers", "100.00 USD", null),
                (balanceId, "BalanceDiffers", "100.01 NZD", null),
            }));
    }

    [Test]
    public async Task With_several_reasons_at_once_every_one_is_given()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await Change(bank, feedId, set => set.SetProperty(feed => feed.StoppedSince, Now).SetProperty(feed => feed.StopReason, "balanceDiffers"));
        bank.Arriving.Account(account).Credit("2", 1m);
        bank.Arriving.BusinessDate = A.AddDays(1);
        await bank.Payments.LeftWaiting(account);
        await bank.Hold(A.AddDays(30));

        var found = NotReady(await Checked(bank));

        Assert.That(found.Reasons, Is.EqualTo(new[] { CarryOverReason.Held, CarryOverReason.WaitingWork, CarryOverReason.BusinessDateDiffers }));
        Assert.That(found.Feeds.Single().Reasons, Is.EqualTo(new[] { CarryOverReason.Stopped, CarryOverReason.BalanceDiffers }));
        Assert.That((found.Accepted, found.BackendDate, found.Waiting), Is.EqualTo(((BusinessDate?)A, (BusinessDate?)A.AddDays(1), new WaitingNumbers(1, 0, 0))));
    }

    [Test]
    public async Task A_backend_that_gives_no_date_is_unreachable_and_its_date_is_left_out()
    {
        await using var bank = await Start();
        await bank.Feed("NZD", 100m);
        bank.Arriving.BusinessDateUnreachable = "away";

        var found = NotReady(await Checked(bank));

        Assert.That((found.Reasons.Single(), found.BackendDate), Is.EqualTo((CarryOverReason.BackendUnreachable, (BusinessDate?)null)));
    }

    /// <summary>R16: what does not cross.</summary>
    [Test]
    public async Task Each_kind_of_waiting_work_stands_in_the_way()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 1000m);
        await bank.Payments.LeftWaiting(account);
        Assert.That(NotReady(await Checked(bank)).Waiting, Is.EqualTo(new WaitingNumbers(1, 0, 0)));

        await bank.Payments.RecallLeftWaiting(await bank.Payments.Inward(account));
        Assert.That(NotReady(await Checked(bank)).Waiting, Is.EqualTo(new WaitingNumbers(1, 1, 0)));

        await bank.Payments.Set(await bank.Payments.Inward(account), "settling");
        var found = NotReady(await Checked(bank));
        Assert.That((found.Waiting, found.Reasons.Single()), Is.EqualTo((new WaitingNumbers(1, 1, 1), CarryOverReason.WaitingWork)));
    }

    /// <summary>R16: what crosses.</summary>
    [Test]
    public async Task An_accepted_payment_one_that_was_sent_a_credit_that_waits_for_a_window_and_a_window_that_was_asked_for_do_not()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 1000m);
        await bank.Payments.Booked(account);
        await bank.Payments.ComesBack(await bank.Payments.Booked(account, "pay-2"));
        await bank.Payments.Inward(account);

        Assert.That(Ready(await Checked(bank)).Waiting, Is.EqualTo(new WaitingNumbers(0, 0, 0)));
    }

    /// <summary>R7.</summary>
    [Test]
    public async Task A_withdrawn_feed_and_one_with_no_backend_are_not_of_the_carry_over_and_do_not_stand_in_its_way()
    {
        await using var bank = await Start();
        var (_, feedId) = await bank.Feed("NZD", 100m);
        var (withdrawn, withdrawnId) = await StartedFeed(bank.Store);
        await PutIn(bank.Store, withdrawnId, Left);
        await Withdrawn(bank.Store, withdrawn);
        await StartedFeed(bank.Store);

        Assert.That(Ready(await Checked(bank)).Feeds.Select(feed => feed.FeedId), Is.EqualTo(new[] { feedId }));
    }

    [Test]
    public async Task A_feed_that_is_in_the_next_backend_already_is_left_out()
    {
        await using var bank = await Start();
        var (_, feedId) = await bank.Feed("NZD", 100m);
        var (_, there) = await bank.Feed("NZD", 100m);
        await PutIn(bank.Store, there, Next);

        Assert.That(Ready(await Checked(bank)).Feeds.Select(feed => feed.FeedId), Is.EqualTo(new[] { feedId }));
    }

    [Test]
    public async Task A_feed_in_a_backend_that_is_neither_of_the_two_is_a_third()
    {
        await using var bank = await Start();
        await bank.Feed("NZD", 100m);
        var (_, feedId) = await bank.Feed("NZD", 100m);
        await PutIn(bank.Store, feedId, "other");

        Assert.That(await Checked(bank), Is.EqualTo(new CarryOverCheckOutcome.ThirdBackend()));
    }

    [Test]
    public async Task With_no_feed_in_the_backend_that_is_left_there_is_nothing_to_carry_over()
    {
        await using var bank = await Start();
        Assert.That(await Checked(bank), Is.EqualTo(new CarryOverCheckOutcome.NothingToCarryOver()), "no feed");

        await StartedFeed(bank.Store);
        var (_, feedId) = await bank.Feed("NZD", 100m);
        await PutIn(bank.Store, feedId, Next);
        Assert.That(await Checked(bank), Is.EqualTo(new CarryOverCheckOutcome.NothingToCarryOver()), "feeds that were never in it");
        Assert.That(bank.Arriving.Calls(), Is.Zero, "no backend is asked");
    }

    [Test]
    public async Task Feeds_that_went_on_before_are_carried_over_already_each_as_its_record_has_it()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await PutIn(bank.Store, feedId, Next);
        await using (var context = Contexts(bank.Store).Create())
        {
            context.FeedCarryOvers.Add(new FeedCarryOverRecord
            {
                FeedId = feedId, FromBackend = Left, ToBackend = Next, AtSequenceNumber = 1, Currency = Currency.FromCode("NZD"), StatementBalance = Money.Of(100m, Currency.FromCode("NZD")),
                PositionLeft = "after:1", PositionGiven = "1:1", BusinessDate = A, CarriedOverAt = Now, CarriedOverBy = "ana",
            });
            await context.SaveChangesAsync();
        }

        // The feed has gone on since.
        bank.Arriving.Account(account).Credit("2", 1m);
        await IntakeRunTests.Run(bank.Store, bank.Arriving, feedId, businessDate: A);

        var outcome = await Checked(bank);

        Assert.That(outcome, Is.InstanceOf<CarryOverCheckOutcome.AlreadyCarriedOver>());
        Assert.That(((CarryOverCheckOutcome.AlreadyCarriedOver)outcome).Feeds.Select(Text), Is.EqualTo(new[] { $"{feedId} {account} 1 100.00 NZD none 1:1" }));
    }

    [TestCase("canned", "canned")]
    [TestCase("Canned", "next")]
    [TestCase("canned", "")]
    [TestCase("canned", "a name of it")]
    [TestCase("canned", "abcdefghijklmnopqrstu")]
    public async Task Two_texts_that_are_no_names_of_two_backends_are_told_apart_and_nothing_is_read(string from, string to)
    {
        await using var bank = await Start();

        Assert.That(await bank.Checking().Check(from, to, CancellationToken.None), Is.EqualTo(new CarryOverCheckOutcome.NotTwoBackends()));
    }

    [Test]
    public async Task A_port_that_throws_and_a_page_that_does_not_move_are_faults()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        var next = bank.Arriving.Account(account);
        next.Throws = new InvalidOperationException("broken adapter");
        Assert.That(async () => await bank.Check(), Throws.InvalidOperationException.With.Message.EqualTo("broken adapter"));

        next.Throws = null;
        next.Override = _ => new ActivityAnswer.Found(ActivityPage.Of([next.MovementOf("1", Direction.Credit, 1m)], CannedAccount.PositionAfter(1), isLast: false, balance: null));
        Assert.That(async () => await bank.Check(), Throws.InvalidOperationException);
        Assert.That(next.Calls, Is.EqualTo(3), "the second read shows that the position stands still, and there is no third");
    }

    /// <summary>The check, and that it wrote nothing in either store.</summary>
    private static async Task<CarryOverCheckOutcome> Checked(TwoBackends bank, bool onTheNext = true, bool withABackend = true)
    {
        var before = await EveryRow(bank.Store);
        var outcome = await bank.Check(onTheNext, withABackend);
        Assert.That(await EveryRow(bank.Store), Is.EqualTo(before), "the check changes nothing");
        return outcome;
    }

    private static CarryOver Ready(CarryOverCheckOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<CarryOverCheckOutcome.Ready>());
        return ((CarryOverCheckOutcome.Ready)outcome).Found;
    }

    private static CarryOver NotReady(CarryOverCheckOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<CarryOverCheckOutcome.NotReady>());
        return ((CarryOverCheckOutcome.NotReady)outcome).Found;
    }

    private static string Text(CarryOverFeed feed) =>
        $"{feed.FeedId} {feed.AccountNumber} {feed.LastSequenceNumber} {feed.LastStatementBalance.ToLogText()} {feed.BackendBalance?.ToLogText() ?? "none"} {feed.PositionGiven?.Text ?? "none"}";

    private static async Task Change(TwoBackends bank, int feedId, Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<FeedRecord>> set)
    {
        await using var context = Contexts(bank.Store).Create();
        Assert.That(await context.Feeds.Where(feed => feed.FeedId == feedId).ExecuteUpdateAsync(set), Is.EqualTo(1));
    }
}
