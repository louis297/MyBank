using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE2 R21 and R24: the two steps of the list that call Core.Interest.</summary>
public sealed class InterestStepTests : EodFixture
{
    /// <summary>A month of closes: the first of April pays what the days of March accrued, and accrues by the balance with that in it.</summary>
    [Test]
    public async Task Each_date_accrues_and_the_first_of_a_month_pays_before_it_accrues()
    {
        await InFastForward("NZD");
        await Database.OpenAccountWith(Money.Of(1000m, Nzd), await Database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: At(3.65m), clock: Clock), clock: Clock);
        var april = BusinessDate.Of(2027, 4, 1);

        await Database.MoveTheBusinessDateOn(31, Clock);
        Assert.That(await Run(april, OfTheHosts()), Is.EqualTo(Closed(april.AddDays(1))));

        for (var date = First; date != april; date = date.AddDays(1))
        {
            Assert.That(await RecordedOf(date), Is.EqualTo(ThreeSteps(paid: 0, accrued: 1)), date.ToString());
        }

        Assert.That(await RecordedOf(april), Is.EqualTo(ThreeSteps(paid: 1, accrued: 1)));
        await using var context = Interest.Store.InterestStore.Contexts(Database.Core).Create();
        Assert.That(context.InterestPayments.Single().Amount, Is.EqualTo(Money.Of(3.10m, Nzd)));
        Assert.That(context.Accruals.Single(row => row.BusinessDate == april).Balance, Is.EqualTo(Money.Of(1003.10m, Nzd)));
    }

    [Test]
    public async Task Asked_to_stop_neither_has_ended()
    {
        await InFastForward("NZD");
        await Closing().Start(First, CancellationToken.None);

        foreach (var step in Both())
        {
            Assert.That(await step.Run(First, new CancellationToken(canceled: true), CancellationToken.None), Is.EqualTo(new StepOutcome.StopAsked()), step.Name.Value);
        }
    }

    [Test]
    public async Task Without_the_lock_on_the_business_date_each_is_told_to_try_again_later()
    {
        await InFastForward("NZD");
        await Closing().Start(First, CancellationToken.None);
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");

        foreach (var step in Both(Short))
        {
            Assert.That(await step.Run(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(new StepOutcome.TryAgainLater()), step.Name.Value);
        }
    }

    [Test]
    public async Task For_a_date_that_is_not_closing_each_throws()
    {
        await InFastForward("NZD");

        foreach (var step in Both())
        {
            await Assert.ThatAsync(
                () => step.Run(First, CancellationToken.None, CancellationToken.None), Throws.InvalidOperationException.With.Message.Contains("2027-03-01"), step.Name.Value);
        }
    }

    private IReadOnlyList<IEodStep> Both(TimeSpan? lockTimeout = null) => [new PayInterestStep(Paying(lockTimeout)), new AccrueInterestStep(Accruing(lockTimeout))];

    private static Tiers At(decimal rate) => Tiers.Of([Tier.Of(Money.Zero(Nzd), AnnualRate.Of(rate))]);
}
