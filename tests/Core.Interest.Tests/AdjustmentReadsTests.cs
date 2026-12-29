using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Interest.WriteOffs;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE6 R21 to R23: the reads of the interest adjustments of an account, of the days of one, and of its interest write-offs.</summary>
public sealed class AdjustmentReadsTests : InterestFixture
{
    private static readonly AccountNumber Nobodys = AccountNumber.Of("99-0001-0989981-001");

    private AccountReading Accounts => new(AccountsStore.Contexts(Database.Core));

    [Test]
    public async Task The_interest_adjustments_of_an_account_are_read_from_a_date_on()
    {
        await Start();
        var (account, another) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        await CloseUpTo(Day(5));
        await Credit(account, 1000m, valueDate: Day(3));
        await CloseUpTo(Day(8));
        await Debit(account, 500m, valueDate: Day(7));
        await CloseUpTo(Day(9));
        var (first, second) = (new InterestAdjustment(Day(5), Unrounded(0.2m), Day(3)), new InterestAdjustment(Day(8), Unrounded(-0.05m), Day(7)));

        var page = await AdjustmentPageOf(account, First.AddDays(-1));

        Assert.That((page.Number, page.More), Is.EqualTo((account, false)));
        Assert.That(page.Adjustments, Is.EqualTo(new[] { first, second }));
        Assert.That((await AdjustmentPageOf(account, Day(5))).Adjustments, Is.EqualTo(new[] { first, second }), "from the date of the first");
        Assert.That((await AdjustmentPageOf(account, Day(6))).Adjustments, Is.EqualTo(new[] { second }));
        Assert.That((await AdjustmentPageOf(account, Day(9))).Adjustments, Is.Empty, "from a date after the last");
        Assert.That((await AdjustmentPageOf(another, First)).Adjustments, Is.Empty);
    }

    [Test]
    public async Task A_page_has_a_hundred_interest_adjustments_and_says_whether_there_are_more()
    {
        await Start();
        WroteWrongInterest = true;
        var account = await AccountThatHolds(0m);
        await WriteAdjustments((await IdOf(account)).Value, [.. Enumerable.Range(2, 130).Select(Day)]);

        var (first, second) = (await AdjustmentPageOf(account, First), await AdjustmentPageOf(account, Day(102)));

        Assert.That((first.Adjustments.Count, first.Adjustments[^1].Date, first.More), Is.EqualTo((100, Day(101), true)));
        Assert.That((second.Adjustments.Count, second.Adjustments[0].Date, second.More), Is.EqualTo((30, Day(102), false)));
        Assert.That((await AdjustmentPageOf(account, Day(32))).More, Is.False, "the last hundred, to the last one");
        Assert.That((await AdjustmentPageOf(account, Day(31))).More, Is.True);
    }

    [Test]
    public async Task The_days_of_an_interest_adjustment_are_read_from_a_date_on()
    {
        await Start();
        var account = await AccountThatWasCreditedLate();
        await CloseUpTo(Day(36));

        var page = (AdjustedDaysAnswer.Page)await DaysOf(account, Day(35), Day(30));

        Assert.That((page.Number, page.BusinessDate, page.More), Is.EqualTo((account, Day(35), false)));
        Assert.That(
            page.Days,
            Is.EqualTo(Enumerable.Range(30, 5).Select(day => new AdjustedDay(
                Day(day), NzdOf(day == 30 ? 2330.92m : 2336.21m), NzdOf(day == 30 ? 3330.92m : 3336.21m), RateSetNumber.First, Unrounded(0.1m)))));
        var all = (AdjustedDaysAnswer.Page)await DaysOf(account, Day(35), Day(10));
        Assert.That((all.Days.Count, all.Days[0].Date, all.Days[^1].Date, all.More), Is.EqualTo((25, Day(10), Day(34), false)));
        Assert.That(((AdjustedDaysAnswer.Page)await DaysOf(account, Day(35), Day(35))).Days, Is.Empty, "from a date after the last day");
        Assert.That(await DaysOf(account, Day(34), Day(10)), Is.EqualTo(new AdjustedDaysAnswer.NoAdjustment()));
    }

    [Test]
    public async Task A_page_has_a_hundred_days_and_says_whether_there_are_more()
    {
        await Start();
        WroteWrongInterest = true;
        var account = await AccountThatHolds(0m);
        await WriteAdjustments((await IdOf(account)).Value, [Day(131)], days: 130);

        var first = (AdjustedDaysAnswer.Page)await DaysOf(account, Day(131), First);
        var second = (AdjustedDaysAnswer.Page)await DaysOf(account, Day(131), Day(101));

        Assert.That((first.Days.Count, first.Days[^1].Date, first.More), Is.EqualTo((100, Day(100), true)));
        Assert.That((second.Days.Count, second.Days[0].Date, second.More), Is.EqualTo((30, Day(101), false)));
        Assert.That(((AdjustedDaysAnswer.Page)await DaysOf(account, Day(131), Day(31))).More, Is.False, "the last hundred, to the last one");
    }

    [Test]
    public async Task The_interest_write_offs_of_an_account_are_read_after_an_id()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        var (one, two) = (await Credit(account, 1000m), await Credit(account, 1000m));
        await CloseUpTo(Day(33));
        await Reverse(one);
        await CloseUpTo(Day(34));
        await WriteOff(account, expected: NzdOf(2.70m));
        await Reverse(two);
        await CloseUpTo(Day(35));
        await WriteOff(account, expected: NzdOf(3.30m));

        var page = await WriteOffPageOf(account, 0);

        Assert.That(page.WriteOffs, Is.EqualTo((await WriteOffsOf(account)).Select(InterestWriteOff.Of)));
        Assert.That((page.Number, page.WriteOffs.Count, page.More), Is.EqualTo((account, 2, false)));
        Assert.That((await WriteOffPageOf(account, page.WriteOffs[0].Id.Value)).WriteOffs, Is.EqualTo(new[] { page.WriteOffs[1] }));
        Assert.That((await WriteOffPageOf(account, page.WriteOffs[1].Id.Value)).WriteOffs, Is.Empty);
        Assert.That((await WriteOffPageOf(await AccountThatHolds(0m), 0)).WriteOffs, Is.Empty, "an account that never had one");
    }

    [Test]
    public async Task A_page_has_a_hundred_interest_write_offs_and_says_whether_there_are_more()
    {
        await Start();
        WroteWrongInterest = true;
        var account = await AccountThatHolds(0m);
        await Write101WriteOffs((await IdOf(account)).Value);

        var first = await WriteOffPageOf(account, 0);
        var second = await WriteOffPageOf(account, first.WriteOffs[^1].Id.Value);

        Assert.That((first.WriteOffs.Count, first.More), Is.EqualTo((100, true)));
        Assert.That((second.WriteOffs.Single().Date, second.More), Is.EqualTo((Day(101), false)));
        Assert.That((await WriteOffPageOf(account, first.WriteOffs[0].Id.Value)).More, Is.False, "the last hundred, to the last one");
    }

    [Test]
    public async Task An_account_that_nobody_has_is_unknown()
    {
        await Start();

        Assert.That(await new InterestAdjustmentsReading(InterestStore.Contexts(Database.Core), Accounts).Read(Nobodys, First, CancellationToken.None), Is.Null);
        Assert.That(await DaysOf(Nobodys, Day(2), First), Is.EqualTo(new AdjustedDaysAnswer.UnknownAccount()));
        Assert.That(await new InterestWriteOffsReading(InterestStore.Contexts(Database.Core), Accounts).Read(Nobodys, 0, CancellationToken.None), Is.Null);
    }

    /// <summary>The read of the interest of an account (PE2 R27), with accrued interest below zero.</summary>
    [Test]
    public async Task The_interest_of_an_account_that_was_paid_too_much_reads_below_zero()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();

        var interest = await new InterestReading(InterestStore.Contexts(Database.Core), Accounts).Read(account, CancellationToken.None);

        Assert.That(interest, Is.EqualTo(new AccountInterest(account, Snzd, Unrounded(-2.9991m), NzdOf(-3m), Day(33))));
    }

    private async Task<InterestAdjustmentPage> AdjustmentPageOf(AccountNumber account, BusinessDate from) =>
        (await new InterestAdjustmentsReading(InterestStore.Contexts(Database.Core), Accounts).Read(account, from, CancellationToken.None))!;

    private Task<AdjustedDaysAnswer> DaysOf(AccountNumber account, BusinessDate businessDate, BusinessDate from) =>
        new AdjustedDaysReading(InterestStore.Contexts(Database.Core), Accounts).Read(account, businessDate, from, CancellationToken.None);

    private async Task<InterestWriteOffPage> WriteOffPageOf(AccountNumber account, long after) =>
        (await new InterestWriteOffsReading(InterestStore.Contexts(Database.Core), Accounts).Read(account, after, CancellationToken.None))!;

    /// <summary>Writes an interest adjustment of an account for each of some dates, past the code that makes them, each with adjusted days from the day 1 on.</summary>
    private async Task WriteAdjustments(long account, IReadOnlyList<BusinessDate> dates, int days = 0)
    {
        await using var context = InterestStore.Contexts(Database.Core).Create();
        context.Accruals.AddRange(Enumerable.Range(1, days).Select(day => new AccrualRecord
        {
            AccountId = account, BusinessDate = Day(day), Currency = Nzd, Amount = Unrounded(0m), Balance = NzdOf(0m), RateSetNumber = 1,
        }));
        context.InterestAdjustments.AddRange(dates.Select(date => new InterestAdjustmentRecord
        {
            AccountId = account, BusinessDate = date, Currency = Nzd, Amount = Unrounded(0m), FirstValueDate = First,
        }));
        await context.SaveChangesAsync();
        context.InterestAdjustmentDays.AddRange(dates.SelectMany(date => Enumerable.Range(1, days).Select(day => new InterestAdjustmentDayRecord
        {
            AccountId = account, BusinessDate = date, AccrualDate = Day(day), Currency = Nzd, BalanceBefore = NzdOf(0m), BalanceAfter = NzdOf(0m), RateSetNumber = 1,
            Amount = Unrounded(0m),
        })));
        await context.SaveChangesAsync();
    }

    /// <summary>Writes an interest write-off of an account for each of the days 1 to 101, past the code that makes them, each with a posting that is none of a write-off.</summary>
    private async Task Write101WriteOffs(long account)
    {
        for (var at = 0; at < 101; at++)
        {
            await PostToTheGl(Cash, Pair.Payable, 1m);
        }

        var postings = await PostingsOf(PostingKind.Movement);
        await using var context = InterestStore.Contexts(Database.Core).Create();
        foreach (var (posting, day) in postings.Zip(Enumerable.Range(1, 101)))
        {
            context.InterestWriteOffs.Add(new InterestWriteOffRecord
            {
                AccountId = account, BusinessDate = Day(day), Currency = Nzd, AccruedInterest = Unrounded(-1m), Amount = NzdOf(1m), PostingId = posting.Id.Value,
                Reason = "None", WrittenOffBy = "ana", WrittenOffAt = Clock.GetUtcNow(),
            });
            await context.SaveChangesAsync();
        }
    }
}
