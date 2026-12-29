using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Eod.Tests;

/// <summary>
/// Step 10 of the closing demo of PE, and PE3 R17: catch-up on the real calendar with the steps of the hosts. What a tick does with many missed dates, whatever the steps
/// are, is in <see cref="ManyDatesTests"/>.
/// </summary>
public sealed class CatchUpTests : EodFixture
{
    private static readonly BusinessDate April = BusinessDate.Of(2027, 4, 1);

    [Test]
    public async Task Three_missed_dates_have_an_accrual_each_and_until_they_are_closed_the_core_takes_no_business()
    {
        await OnTheRealCalendar("NZD");
        var product = await ProductThatPays365();
        var thousand = await Database.OpenAccountWith(Money.Of(1000m, Nzd), product, clock: Clock);
        await Database.OpenAccountWith(Money.Of(2500m, Nzd), product, clock: Clock);
        var cash = await Cash();

        // It is the afternoon of the fourth day, and bank-worker was away for three midnights.
        Clock.SetUtcNow(Afternoon.AddDays(3));
        Assert.That(await Credit(thousand, 1m, cash), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()), "while the date is due");
        var meanwhile = new List<(BusinessDate, AccountPostingOutcome)>();

        await Tick(step => new OvertakenStep(step, async () => meanwhile.Add(((await Stands()).Date, await Credit(thousand, 1m, cash)))));

        Assert.That(await Stands(), Is.EqualTo((Day(4), BusinessDateState.Open)));
        var missed = Enumerable.Range(1, 3).Select(Day).ToList();
        Assert.That(meanwhile, Is.EqualTo(missed.SelectMany(date => Enumerable.Repeat((date, (AccountPostingOutcome)new AccountPostingOutcome.TryAgainLater()), 5))), "in each step");
        Assert.That(await Accruals(), Is.EqualTo(missed.SelectMany(date => new[] { (date, 1000m, "0.10000000"), (date, 2500m, "0.25000000") })));
        Assert.That(
            (await Recorded()).Select(row => (row.Date, row.Step, row.Counted)),
            Is.EqualTo(missed.SelectMany(_ => FiveSteps(accrued: 2), (date, step) => (date, step.Step, step.Counted))));
        Assert.That((await ProofRuns()).Select(proof => (proof.RunOn, proof.Books)), Is.EqualTo(missed.Select(date => (date, ProvedBooks.Agree))));

        Assert.That(await Credit(thousand, 1m, cash), Is.InstanceOf<AccountPostingOutcome.Posted>().With.Property("BookingDate").EqualTo(Day(4)), "once they are closed");
    }

    /// <summary>
    /// The account holds 1,000.00 for 29 days and 2,000.00 for two, so March earns 2.90 and 0.40. The customer gave no tax number: 45% of the 3.30 is 1.485, which rounds to
    /// 1.49. On the first of April, and on the second, the account earns by the 2,001.81 that it holds then.
    /// </summary>
    [Test]
    public async Task A_first_of_a_month_that_was_missed_pays_on_its_own_date_also_when_the_catch_up_fails_on_it()
    {
        await OnTheRealCalendar("NZD");
        var account = await Database.OpenAccount(await ProductThatPays365(), await Database.OpenCustomerWithNoTaxData(clock: Clock), Clock);
        var cash = await Cash();
        Assert.That(await Credit(account, 1000m, cash), Is.InstanceOf<AccountPostingOutcome.Posted>());
        Clock.SetUtcNow(Afternoon.AddDays(29));
        await Tick();
        Assert.That(await Credit(account, 1000m, cash), Is.InstanceOf<AccountPostingOutcome.Posted>().With.Property("BookingDate").EqualTo(BusinessDate.Of(2027, 3, 30)));

        // The accrual step of the first of April fails, after that date has paid its interest.
        Clock.SetUtcNow(Afternoon.AddDays(33));
        await Tick(step => step is AccrueInterestStep ? new OvertakenStep(step, FailsInApril) : step);
        await IsClosing(April);
        Assert.That(RunLog.At(LogLevel.Error), Has.Exactly(1).Items);
        Assert.That(await RecordedOf(April), Is.EqualTo(new[] { ("payInterest", (long?)1), ("accrueInterest", null) }));

        Clock.Advance(TimeSpan.FromHours(1));
        await Tick();

        Assert.That(await Stands(), Is.EqualTo((BusinessDate.Of(2027, 4, 3), BusinessDateState.Open)));
        await using var interest = InterestStore.Contexts(Database.Core).Create();
        var payment = await interest.InterestPayments.AsNoTracking().SingleAsync();
        Assert.That((payment.BusinessDate, payment.AccruedInterest.ToString(), payment.Amount.Amount), Is.EqualTo((April, "3.30000000", 3.30m)));
        Assert.That(await BookedOn(PostingKind.Interest), Is.EqualTo(new[] { April }));
        Assert.That(await BookedOn(PostingKind.Tax), Is.EqualTo(new[] { April }));
        Assert.That(
            await Accruals(),
            Is.EqualTo(Enumerable.Range(1, 33).Select(day => day switch
            {
                <= 29 => (Day(day), 1000m, "0.10000000"),
                <= 31 => (Day(day), 2000m, "0.20000000"),
                _ => (Day(day), 2001.81m, "0.20018100"),
            })));
        Assert.That(await RecordedOf(April), Is.EqualTo(FiveSteps(paid: 1, accrued: 1)));
        Assert.That((await ProofRuns()).Select(proof => (proof.RunOn, proof.Books)), Is.EqualTo(Enumerable.Range(1, 33).Select(day => (Day(day), ProvedBooks.Agree))));
    }

    /// <summary>What is done before a step that is to fail on the first of April, and on no date before it.</summary>
    private async Task FailsInApril()
    {
        if ((await Stands()).Date == April)
        {
            throw new InvalidOperationException("The step fails on this date.");
        }
    }

    /// <summary>One tick of bank-worker, with the steps of the hosts, each as the test has it.</summary>
    private Task Tick(Func<IEodStep, IEodStep>? each = null) => Eod(null, [.. OfTheHosts().Select(each ?? (step => step))]).Run(CancellationToken.None, CancellationToken.None);

    private Task<ProductCode> ProductThatPays365() =>
        Database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of([Tier.Of(Money.Zero(Nzd), AnnualRate.Of(3.65m))]), clock: Clock);

    private Task<AccountPostingOutcome> Credit(AccountNumber account, decimal amount, GlAccountNumber from) =>
        new AccountPostings(Transactions(), Taking, Engine(), new PostingReading(LedgerStore.Contexts(Database.Core)), NullLogger<AccountPostings>.Instance).Credit(
            LedgerFixtures.PostingReference(), account, Money.Of(amount, Nzd), from, null, null, AskedBy.Of("local"), CancellationToken.None);

    /// <summary>The accruals, by their dates and then by their accounts, each with the balance that it was worked out from.</summary>
    private async Task<IReadOnlyList<(BusinessDate Date, decimal Balance, string Amount)>> Accruals()
    {
        await using var context = InterestStore.Contexts(Database.Core).Create();
        var rows = await context.Accruals.AsNoTracking().OrderBy(row => row.BusinessDate).ThenBy(row => row.AccountId).ToListAsync();
        return rows.ConvertAll(row => (row.BusinessDate, row.Balance.Amount, row.Amount.ToString()));
    }

    private async Task<IReadOnlyList<BusinessDate>> BookedOn(PostingKind kind)
    {
        await using var context = LedgerStore.Contexts(Database.Core).Create();
        return await context.Postings.AsNoTracking().Where(row => row.PostingKind == kind).OrderBy(row => row.PostingId).Select(row => row.BookingDate).ToListAsync();
    }
}
