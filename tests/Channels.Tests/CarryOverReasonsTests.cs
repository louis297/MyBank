using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R8 to R10: what stands in the way of a carry-over, of a feed in the backend that it leaves, of one in the backend that it goes on in, and of the bank.</summary>
public sealed class CarryOverReasonsTests
{
    private static readonly BusinessDate A = BusinessDate.Of(2026, 12, 8);
    private static readonly BusinessDate Before = BusinessDate.Of(2026, 12, 7);
    private static readonly WaitingNumbers None = new(0, 0, 0);

    // ---- A feed that leaves (R9) ----

    [Test]
    public void A_feed_that_agreed_at_its_last_entry_with_the_latest_accepted_date_is_ready_to_leave() =>
        Assert.That(new LeavingFeed(LeftBefore: false, Stopped: false, 5, Check(at: 5, A)).Reason(A), Is.Null);

    [Test]
    public void A_feed_with_no_entry_that_agreed_is_ready_to_leave() =>
        Assert.That(new LeavingFeed(LeftBefore: false, Stopped: false, 0, new LatestCheck(0, Nzd(0m), Nzd(0m), A)).Reason(A), Is.Null);

    private static IEnumerable<TestCaseData> Leaving()
    {
        yield return new TestCaseData(new LeavingFeed(LeftBefore: true, Stopped: true, 5, Check(at: 5, A)), CarryOverReason.LeftBefore).SetName("A feed that left the backend before has left it, also when it is stopped");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: true, Stopped: false, 5, Check(at: 5, A)), CarryOverReason.LeftBefore).SetName("A feed that left the backend before has left it, also when it agreed");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: true, 5, Check(at: 5, A)), CarryOverReason.Stopped).SetName("A stopped feed is stopped, also when its latest check agreed");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: true, 5, null), CarryOverReason.Stopped).SetName("A stopped feed with no check is stopped");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: false, 5, null), CarryOverReason.NotChecked).SetName("A feed with no check is not checked");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: false, 5, new LatestCheck(5, Nzd(125m), Nzd(124.99m), A)), CarryOverReason.NotChecked).SetName("A feed whose latest check differs is not checked");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: false, 6, Check(at: 5, A)), CarryOverReason.NotChecked).SetName("A feed that agreed at an earlier entry is not checked");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: false, 6, Check(at: 5, Before)), CarryOverReason.NotChecked).SetName("A feed that agreed at an earlier entry and on another date is not checked");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: false, 5, Check(at: 5, Before)), CarryOverReason.CheckedOnAnotherDate).SetName("A feed that agreed with the date before is checked on another date");
        yield return new TestCaseData(new LeavingFeed(LeftBefore: false, Stopped: false, 5, Check(at: 5, null)), CarryOverReason.CheckedOnAnotherDate).SetName("A feed that agreed with no date is checked on another date");
    }

    [TestCaseSource(nameof(Leaving))]
    public void A_feed_that_is_not_ready_has_the_first_reason_that_holds(LeavingFeed feed, CarryOverReason reason) => Assert.That(feed.Reason(A), Is.EqualTo(reason));

    [TestCase(true)]
    [TestCase(false)]
    public void With_no_accepted_date_no_feed_is_ready(bool checkHasADate) =>
        Assert.That(new LeavingFeed(LeftBefore: false, Stopped: false, 5, Check(at: 5, checkHasADate ? A : null)).Reason(null), Is.EqualTo(CarryOverReason.CheckedOnAnotherDate));

    // ---- A feed that goes on (R10) ----

    [Test]
    public async Task A_feed_goes_on_after_the_last_of_three_pages()
    {
        var account = new CannedAccount("next", Currency.FromCode("NZD")) { PageSize = 2 }.Credit("1", 100m).Debit("2", 30m).Credit("3", 50m).Debit("4", 20m).Credit("5", 25m);

        var (arrival, pages) = await Read(account, Nzd(125m));

        Assert.That((arrival, pages), Is.EqualTo((new Arrival.GoesOn(CannedAccount.PositionAfter(5), Nzd(125m)), 3)));
    }

    [Test]
    public async Task An_account_with_no_activity_gives_no_position_and_is_held_to_a_balance_of_zero()
    {
        var account = new CannedAccount("next", Currency.FromCode("NZD"));

        Assert.That((await Read(account, Nzd(0m))).Arrival, Is.EqualTo(new Arrival.GoesOn(null, Nzd(0m))));
        Assert.That((await Read(account, Nzd(0.01m))).Arrival, Is.EqualTo(new Arrival.CannotGoOn(CarryOverReason.BalanceDiffers, Nzd(0m))));
    }

    [TestCase("NZD", "124.99")]
    [TestCase("NZD", "125.01")]
    [TestCase("JPY", "124")]
    [TestCase("KWD", "124.999")]
    public async Task A_balance_that_differs_by_the_smallest_unit_differs(string currency, string balance)
    {
        var of = Currency.FromCode(currency);
        Assert.That(Money.TryRead(balance, of, out var given), Is.True);
        var account = new CannedAccount("next", of) { Balance = given }.Credit("1", 1m);

        Assert.That((await Read(account, Money.Of(125m, of))).Arrival, Is.EqualTo(new Arrival.CannotGoOn(CarryOverReason.BalanceDiffers, given)));
    }

    [Test]
    public async Task A_balance_in_another_currency_is_a_currency_that_differs_also_when_the_number_is_the_same()
    {
        var usd = Money.Of(125m, Currency.FromCode("USD"));
        var account = new CannedAccount("next", Currency.FromCode("USD")) { Balance = usd };

        Assert.That((await Read(account, Nzd(125m))).Arrival, Is.EqualTo(new Arrival.CannotGoOn(CarryOverReason.CurrencyDiffers, usd)));
    }

    [Test]
    public async Task An_account_that_the_backend_does_not_have_and_one_that_it_does_not_answer_for_cannot_go_on()
    {
        var unknown = new CannedAccount("next", Currency.FromCode("NZD")) { Unknown = true };
        Assert.That((await Read(unknown, Nzd(0m))).Arrival, Is.EqualTo(new Arrival.CannotGoOn(CarryOverReason.UnknownAccount, null)));

        var away = new CannedAccount("next", Currency.FromCode("NZD")) { PageSize = 1 }.Credit("1", 1m).Credit("2", 1m);
        away.Override = position => position is null ? null : new ActivityAnswer.Unreachable("away");
        Assert.That(await Read(away, Nzd(2m)), Is.EqualTo((new Arrival.CannotGoOn(CarryOverReason.BackendUnreachable, null), 2)), "the second page");
    }

    [Test]
    public void A_page_that_is_not_the_last_and_did_not_move_is_a_fault()
    {
        var account = new CannedAccount("next", Currency.FromCode("NZD"));
        var page = ActivityPage.Of([account.MovementOf("1", Direction.Credit, 1m)], CannedAccount.PositionAfter(1), isLast: false, balance: null);

        Assert.That(Arrival.Of(Nzd(1m), asked: null, new ActivityAnswer.Found(page)), Is.EqualTo(new Arrival.ReadOn(CannedAccount.PositionAfter(1))));
        Assert.That(() => Arrival.Of(Nzd(1m), CannedAccount.PositionAfter(1), new ActivityAnswer.Found(page)), Throws.InvalidOperationException);
    }

    // ---- The bank (R8) ----

    private static IEnumerable<TestCaseData> Bank()
    {
        yield return new TestCaseData(false, None, new BusinessDateAnswer.Found(A), A, Array.Empty<CarryOverReason>()).SetName("A bank with nothing in its way");
        yield return new TestCaseData(false, None, null, A, Array.Empty<CarryOverReason>()).SetName("A bank whose other side was not asked");
        yield return new TestCaseData(true, None, null, A, new[] { CarryOverReason.Held }).SetName("A bank that is held");
        yield return new TestCaseData(false, new WaitingNumbers(1, 0, 0), null, A, new[] { CarryOverReason.WaitingWork }).SetName("An instruction that waits");
        yield return new TestCaseData(false, new WaitingNumbers(0, 1, 0), null, A, new[] { CarryOverReason.WaitingWork }).SetName("A recall that waits");
        yield return new TestCaseData(false, new WaitingNumbers(0, 0, 1), null, A, new[] { CarryOverReason.WaitingWork }).SetName("A clearing booking that waits");
        yield return new TestCaseData(false, None, new BusinessDateAnswer.Unreachable("away"), A, new[] { CarryOverReason.BackendUnreachable }).SetName("A backend that gives no date");
        yield return new TestCaseData(false, None, new BusinessDateAnswer.Found(Before), A, new[] { CarryOverReason.BusinessDateDiffers }).SetName("A backend that gives an earlier date");
        yield return new TestCaseData(false, None, new BusinessDateAnswer.Found(A), Before, new[] { CarryOverReason.BusinessDateDiffers }).SetName("A backend that gives a later date");
        yield return new TestCaseData(false, None, new BusinessDateAnswer.Found(A), null, new[] { CarryOverReason.BusinessDateDiffers }).SetName("A bank with no accepted date");
        yield return new TestCaseData(
            true, new WaitingNumbers(1, 1, 1), new BusinessDateAnswer.Found(Before), A, new[] { CarryOverReason.Held, CarryOverReason.WaitingWork, CarryOverReason.BusinessDateDiffers })
            .SetName("A bank with each of them at once");
    }

    [TestCaseSource(nameof(Bank))]
    public void The_bank_has_every_reason_that_holds(bool held, WaitingNumbers waiting, BusinessDateAnswer? given, BusinessDate? accepted, CarryOverReason[] reasons) =>
        Assert.That(BankReasons.Of(held, waiting, given, accepted), Is.EqualTo(reasons));

    [Test]
    public void A_carry_over_is_ready_only_when_neither_the_bank_nor_any_feed_has_a_reason()
    {
        var ready = new CarryOverFeed(1, "99-0001-0000002-000", 5, Nzd(125m), Nzd(125m), null, []);
        var not = ready with { FeedId = 2, Reasons = [CarryOverReason.Stopped] };

        Assert.That(new CarryOver(true, A, A, None, [], [ready]).IsReady, Is.True);
        Assert.That(new CarryOver(true, A, A, None, [CarryOverReason.Held], [ready]).IsReady, Is.False);
        Assert.That(new CarryOver(true, A, A, None, [], [ready, not]).IsReady, Is.False);
    }

    /// <summary>Reads the account from its start, as a carry-over does, and says how many pages that took.</summary>
    private static async Task<(Arrival Arrival, int Pages)> Read(CannedAccount account, Money lastStatementBalance)
    {
        IntakePosition? position = null;
        for (var pages = 1; ; pages++)
        {
            var arrival = Arrival.Of(lastStatementBalance, position, await account.Answer(position, CancellationToken.None));
            if (arrival is not Arrival.ReadOn on)
            {
                return (arrival, pages);
            }

            position = on.After;
        }
    }

    private static LatestCheck Check(long at, BusinessDate? date) => new(at, Nzd(125m), Nzd(125m), date);

    private static Money Nzd(decimal amount) => Money.Of(amount, Currency.FromCode("NZD"));
}
