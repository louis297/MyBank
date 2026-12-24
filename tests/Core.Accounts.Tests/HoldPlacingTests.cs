using System.Reflection;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R6, R9 to R11 and R21: placing a hold.</summary>
public sealed class HoldPlacingTests : RestraintFixture
{
    private static readonly Currency Kwd = Currency.FromCode("KWD");

    [Test]
    public async Task A_hold_is_written_with_what_was_asked_and_lowers_what_is_available_alone()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await AccountWith(NzdOf(500m)));

        var id = await Placed(PlaceHold(account, NzdOf(120m), request, "Cheque 000117 under inquiry"));

        var row = (await Holds(account)).Single();
        Assert.That((row.HoldId, row.Amount, row.Reason, row.PlacedOn), Is.EqualTo((id.Value, NzdOf(120m), "Cheque 000117 under inquiry", Today)));
        Assert.That((row.PlacedBy, row.PlacedAt, row.RequestId), Is.EqualTo(("local", Afternoon, request.Value)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1).WithHold(NzdOf(120m))));
        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 120m, 380m)));
    }

    [Test]
    public async Task A_hold_is_no_posting()
    {
        await InFastForward();
        var (cash, deposits) = (await Cash(), await Deposits());
        var account = await AccountWith(NzdOf(500m), under: deposits, from: cash);

        await Placed(PlaceHold(account, NzdOf(120m)));

        Assert.That(await Statements.Scalar(Database.Core, "SELECT COUNT(*) FROM core.Posting"), Is.EqualTo(1));
        Assert.That((await BalanceOf(cash), await BalanceOf(deposits)), Is.EqualTo((NzdOf(500m), NzdOf(500m))));
        Assert.That((await Lines(account)).Lines, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Holds_add_up_until_nothing_is_available()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(500m));

        var (first, second) = (await Placed(PlaceHold(account, NzdOf(120m))), await Placed(PlaceHold(account, NzdOf(80m))));

        Assert.That(second.Value, Is.GreaterThan(first.Value));
        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 200m, 300m)));

        await Placed(PlaceHold(account, NzdOf(300m)));

        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 500m, 0m)));
        await Refuses(new RestraintRefusal.InsufficientFunds(NzdOf(0m)), account, NzdOf(0.01m));
    }

    [Test]
    public async Task A_hold_that_the_account_does_not_take_is_refused_and_writes_nothing()
    {
        await OnTheSharedDatabase();
        var nobodys = AccountNumber.Of($"{(await NewAccount()).Value[..^3]}001");
        Assert.That(await PlaceHold(nobodys, NzdOf(1m)), Is.EqualTo(NoHold(new RestraintRefusal.UnknownAccount(nobodys))));

        var held = await AccountWithHold(500m, 120m);
        await Refuses(new RestraintRefusal.WrongCurrency(held, Nzd), held, Money.Of(1m, Usd));
        await Refuses(new RestraintRefusal.WrongCurrency(held, Nzd), held, Money.Of(9000m, Usd));
        await Refuses(new RestraintRefusal.InsufficientFunds(NzdOf(380m)), held, NzdOf(380.01m));
        await Refuses(new RestraintRefusal.InsufficientFunds(NzdOf(0m)), await NewAccount(), NzdOf(0.01m));
        await Refuses(new RestraintRefusal.InsufficientFunds(NzdOf(-80m)), await AccountBelowZero(80m), NzdOf(0.01m));
    }

    [Test]
    public async Task A_refusal_uses_up_no_request_id()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await AccountWith(NzdOf(100m)));
        Assert.That(await PlaceHold(account, NzdOf(101m), request), Is.EqualTo(NoHold(new RestraintRefusal.InsufficientFunds(NzdOf(100m)))));

        await Placed(PlaceHold(account, NzdOf(100m), request));

        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 100m, 0m)));
    }

    [Test]
    public async Task A_repeat_is_told_the_hold_that_it_placed_and_other_content_is_refused()
    {
        await OnTheSharedDatabase();
        var (request, account, another) = (NewRequest(), await AccountWith(NzdOf(100m)), await AccountWith(NzdOf(100m)));
        var id = await Placed(PlaceHold(account, NzdOf(60m), request));
        var entries = PlacingLog.Entries.Count;

        Assert.That(await PlaceHold(account, NzdOf(60m), request), Is.EqualTo(new PlaceHoldOutcome.AlreadyPlaced(id)));
        Assert.That(await PlaceHold(account, NzdOf(60m), request, askedBy: "ana"), Is.EqualTo(new PlaceHoldOutcome.AlreadyPlaced(id)));
        Assert.That(PlacingLog.Entries, Has.Count.EqualTo(entries), "a repeat logs nothing");

        Assert.That(await PlaceHold(account, NzdOf(61m), request), Is.EqualTo(new PlaceHoldOutcome.RequestIdReused()));
        Assert.That(await PlaceHold(another, NzdOf(60m), request), Is.EqualTo(new PlaceHoldOutcome.RequestIdReused()));
        Assert.That(await PlaceHold(AccountNumber.Of($"{account.Value[..^3]}001"), NzdOf(60m), request), Is.EqualTo(new PlaceHoldOutcome.RequestIdReused()));
        Assert.That(await PlaceHold(account, NzdOf(60m), request, "Another reason"), Is.EqualTo(new PlaceHoldOutcome.RequestIdReused()));
        Assert.That(PlacingLog.Entries.Skip(entries).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(Enumerable.Repeat(
            (LogLevel.Warning, $"local sent the request id {request} again, to place a hold. It placed one with other content."), 4)));
        Assert.That(await Holds(account), Has.Count.EqualTo(1));
        Assert.That((await MoneyOf(account), await MoneyOf(another)), Is.EqualTo(((100m, 60m, 40m), (100m, 0m, 100m))));
    }

    [Test]
    public async Task A_hold_is_in_the_currency_of_its_account()
    {
        await OnTheSharedDatabase();
        var (yen, dinar) = (await AccountWith(Money.Of(250m, Jpy)), await AccountWith(Money.Of(2.000m, Kwd)));

        await Placed(PlaceHold(yen, Money.Of(100m, Jpy)));
        await Placed(PlaceHold(dinar, Money.Of(1.005m, Kwd)));

        Assert.That((await ReadAccount(yen))?.Balance.Available, Is.EqualTo(Money.Of(150m, Jpy)));
        Assert.That((await ReadAccount(dinar))?.Balance.Available, Is.EqualTo(Money.Of(0.995m, Kwd)));
    }

    [TestCase("0.00")]
    [TestCase("-1.00")]
    public async Task Money_that_is_not_above_zero_is_a_mistake_of_the_caller(string amount)
    {
        await OnTheSharedDatabase();
        Assert.That(Money.TryRead(amount, Nzd, out var money), Is.True);

        Assert.That(() => PlaceHold(AccountNumber.Of("99-0001-0500007-000"), money!), Throws.ArgumentException);
    }

    [Test]
    public async Task While_the_core_takes_no_business_only_a_repeat_is_answered()
    {
        await InFastForward();
        var (request, account) = (NewRequest(), await AccountWith(NzdOf(100m)));
        var id = await Placed(PlaceHold(account, NzdOf(60m), request));
        await StartAlone();

        Assert.That(await PlaceHold(account, NzdOf(1m)), Is.EqualTo(new PlaceHoldOutcome.TryAgainLater()));
        Assert.That(await PlaceHold(account, NzdOf(60m), request), Is.EqualTo(new PlaceHoldOutcome.AlreadyPlaced(id)));
        Assert.That(await PlaceHold(account, NzdOf(61m), request), Is.EqualTo(new PlaceHoldOutcome.RequestIdReused()));
        Assert.That(await Holds(account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_core_with_no_business_date_places_no_hold()
    {
        await Empty();

        Assert.That(await PlaceHold(AccountNumber.Of("99-0001-0500007-000"), NzdOf(1m)), Is.EqualTo(new PlaceHoldOutcome.TryAgainLater()));
    }

    [Test]
    public async Task A_hold_has_the_business_date_on_which_it_was_placed()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        await OnDay(2);

        await Placed(PlaceHold(account, NzdOf(60m)));

        Assert.That((await Holds(account)).Single().PlacedOn, Is.EqualTo(Day(2)));
    }

    [Test]
    public async Task A_hold_waits_for_what_is_done_with_its_account_and_for_nothing_of_another()
    {
        await OnTheSharedDatabase();
        var (account, another) = (await AccountWith(NzdOf(100m)), await AccountWith(NzdOf(100m)));
        Task<PlaceHoldOutcome> waits;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            waits = PlaceHold(account, NzdOf(60m), lockTimeout: Patient);
            await held.UntilWaiting(1, waits);

            await Placed(PlaceHold(another, NzdOf(60m), lockTimeout: Brief));
            Assert.That(waits.IsCompleted, Is.False);
        }

        await Placed(waits);
    }

    [Test]
    public async Task A_hold_that_does_not_get_the_lock_is_to_be_tried_again_later()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await PlaceHold(account, NzdOf(60m), lockTimeout: Brief), Is.EqualTo(new PlaceHoldOutcome.TryAgainLater()));
        }

        Assert.That(await Holds(account), Is.Empty);
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 0m, 100m)));
    }

    /// <summary>R9: two holds on two accounts are both held open, after each was written. Neither waited.</summary>
    [Test]
    public async Task Holds_on_different_accounts_do_not_wait_for_each_other()
    {
        await OnTheSharedDatabase();
        var (one, other) = (await AccountWith(NzdOf(100m)), await AccountWith(NzdOf(100m)));
        Task<PlaceHoldOutcome>[] both;
        await using (var first = await HeldBalance.AfterThePosting(Database, one))
        await using (var second = await HeldBalance.AfterThePosting(Database, other))
        {
            both = [PlaceHold(one, NzdOf(60m), lockTimeout: Patient), PlaceHold(other, NzdOf(60m), lockTimeout: Patient)];
            await first.UntilWaiting(1, both);
            await second.UntilWaiting(1, both);
        }

        Assert.That(await Task.WhenAll(both), Has.All.InstanceOf<PlaceHoldOutcome.Placed>());
    }

    [Test]
    public async Task Of_a_hold_and_a_debit_at_once_that_the_account_covers_one_of_one_is_refused()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));

        var (hold, debit) = await BothAtOnce(
            account, () => PlaceHold(account, NzdOf(60m), lockTimeout: Patient), () => Debit(account, NzdOf(60m), cash, lockTimeout: Patient));

        if (hold is PlaceHoldOutcome.Placed)
        {
            Assert.That(debit, Is.EqualTo(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(40m)))));
            Assert.That(await MoneyOf(account), Is.EqualTo((100m, 60m, 40m)));
        }
        else
        {
            Assert.That(debit, Is.InstanceOf<AccountPostingOutcome.Posted>());
            Assert.That(hold, Is.EqualTo(NoHold(new RestraintRefusal.InsufficientFunds(NzdOf(40m)))));
            Assert.That(await MoneyOf(account), Is.EqualTo((40m, 0m, 40m)));
        }
    }

    [Test]
    public async Task Of_two_holds_at_once_that_the_account_covers_one_of_one_is_refused()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));

        var (one, other) = await BothAtOnce(account, Ask, Ask);

        Assert.That(new[] { one, other }, Has.One.InstanceOf<PlaceHoldOutcome.Placed>().And.One.EqualTo(NoHold(new RestraintRefusal.InsufficientFunds(NzdOf(40m)))));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 60m, 40m)));

        Task<PlaceHoldOutcome> Ask() => PlaceHold(account, NzdOf(60m), lockTimeout: Patient);
    }

    [Test]
    public async Task Of_two_at_once_under_one_request_id_one_places_the_hold_and_the_other_is_told_so()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await AccountWith(NzdOf(100m)));

        var (one, other) = await BothAtOnce(account, Ask, Ask);

        var id = HoldId.Of((await Holds(account)).Single().HoldId);
        Assert.That(new[] { one, other }, Is.EquivalentTo(new PlaceHoldOutcome[] { new PlaceHoldOutcome.Placed(id), new PlaceHoldOutcome.AlreadyPlaced(id) }));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 60m, 40m)));

        Task<PlaceHoldOutcome> Ask() => PlaceHold(account, NzdOf(60m), request, lockTimeout: Patient);
    }

    [Test]
    public async Task Of_two_at_once_under_one_request_id_on_two_accounts_one_is_run_once_more_and_leaves_nothing()
    {
        await OnTheSharedDatabase();
        var (request, one, other) = (NewRequest(), await AccountWith(NzdOf(100m)), await AccountWith(NzdOf(100m)));
        using var clock = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Ask(one), () => Ask(other));

        Assert.That(outcomes, Has.One.InstanceOf<PlaceHoldOutcome.Placed>().And.One.EqualTo(new PlaceHoldOutcome.RequestIdReused()));
        var (placed, not) = outcomes[0] is PlaceHoldOutcome.Placed ? (one, other) : (other, one);
        Assert.That((await MoneyOf(placed), await MoneyOf(not)), Is.EqualTo(((100m, 60m, 40m), (100m, 0m, 100m))));
        Assert.That(PlacingLog.Entries.Select(entry => entry.Level), Is.EquivalentTo(new[] { LogLevel.Information, LogLevel.Warning }), "the one that was run once more logged once");

        Task<PlaceHoldOutcome> Ask(AccountNumber account) => PlaceHold(account, NzdOf(60m), request, lockTimeout: Patient, time: clock);
    }

    [Test]
    public async Task The_read_of_an_account_does_not_wait_for_a_hold_in_flight()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        Task<PlaceHoldOutcome> hold;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            hold = PlaceHold(account, NzdOf(60m), lockTimeout: Patient);
            await held.UntilWaiting(1, hold);

            Assert.That((await ReadAccount(account, Brief))?.Balance.OnHold, Is.EqualTo(NzdOf(0m)));
        }

        await Placed(hold);
    }

    [Test]
    public async Task A_hold_and_a_refusal_are_each_logged_once_with_no_money_and_no_stated_reason()
    {
        await OnTheSharedDatabase();
        var (first, second, account) = (NewRequest(), NewRequest(), await AccountWith(NzdOf(100m)));

        var id = await Placed(PlaceHold(account, NzdOf(98.76m), first, "Ask Aroha"));
        await PlaceHold(account, NzdOf(98.76m), second, "Ask Aroha");

        Assert.That(PlacingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Placed the hold {id} on the account {account}, for the request {first}, which local sent."),
            (LogLevel.Information, $"Refused to place a hold for the request {second}: insufficientFunds."),
        }));
    }

    /// <summary>What a use case works out itself is not for a caller to give.</summary>
    [TestCase(typeof(HoldPlacing))]
    [TestCase(typeof(HoldReleasing), typeof(HoldId))]
    [TestCase(typeof(AccountFreezePlacing))]
    [TestCase(typeof(AccountFreezeLifting), typeof(AccountFreezeId))]
    [TestCase(typeof(AccountStateChanging))]
    public void No_use_case_that_restrains_an_account_is_given_a_date_or_an_id_that_it_makes(Type useCase, params Type[] ids)
    {
        var given = useCase.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).SelectMany(method => method.GetParameters()).ToList();

        Assert.That(given, Is.Not.Empty);
        Assert.That(
            given.Select(parameter => Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType)
                .Intersect([typeof(BusinessDate), typeof(DateTimeOffset), typeof(AccountId), typeof(HoldId), typeof(AccountFreezeId), typeof(long)]),
            Is.EquivalentTo(ids));
    }

    /// <summary>Holds that a hold is refused for this reason, and leaves no hold and the balance row as it was.</summary>
    private async Task Refuses(RestraintRefusal reason, AccountNumber account, Money money)
    {
        var (holds, before) = ((await Holds(account)).Count, await BalanceRow(account));

        Assert.That(await PlaceHold(account, money), Is.EqualTo(NoHold(reason)));

        Assert.That(await Holds(account), Has.Count.EqualTo(holds));
        Assert.That(await BalanceRow(account), Is.EqualTo(before));
    }

    private async Task<AccountWithLines> Lines(AccountNumber account) =>
        (await new AccountLinesReading(Transactions(), new Ledger.Postings.AccountLines()).Read(account, 0, CancellationToken.None))!;
}
