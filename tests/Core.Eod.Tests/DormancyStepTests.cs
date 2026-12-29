using MyBank.Core.Accounts.Domain;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE5 R11: the step of the list that makes dormant the accounts that no customer has used.</summary>
public sealed class DormancyStepTests : EodFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);

    /// <summary>Of two accounts that were opened on the first date, one is under a product with a period of one day, and the other under one with two.</summary>
    [Test]
    public async Task A_date_makes_dormant_what_is_due_after_its_adjustments_and_before_its_proof()
    {
        await InFastForward("NZD");
        await Database.OpenAccount(await Database.OpenProduct(Nzd, clock: Clock, dormancyPeriod: DormancyPeriod.Of(1)), clock: Clock);
        await Database.OpenAccount(await Database.OpenProduct(Nzd, clock: Clock, dormancyPeriod: DormancyPeriod.Of(2)), clock: Clock);
        await Database.MoveTheBusinessDateOn(1, Clock);

        Assert.That(await Run(Second, OfTheHosts()), Is.EqualTo(Closed(Second.AddDays(1))));

        Assert.That(await RecordedOf(First), Is.EqualTo(FiveSteps()));
        Assert.That(await RecordedOf(Second), Is.EqualTo(FiveSteps(dormant: 1)));
        var run = (await RunReading(OfTheHosts()).Read(Second, CancellationToken.None))!;
        Assert.That(
            run.Steps.Select(step => (step.Step.Value, step.State, step.Count?.Value)),
            Is.EqualTo(new (string, StepState, long?)[]
            {
                ("payInterest", StepState.Ended, 0), ("accrueInterest", StepState.Ended, 0), ("adjustInterest", StepState.Ended, 0), ("makeDormant", StepState.Ended, 1),
                ("proveBooks", StepState.Ended, 0),
            }));
        Assert.That((await ProofRuns()).Select(proof => (proof.RunOn, proof.Books)), Is.EqualTo(new[] { (First, ProvedBooks.Agree), (Second, ProvedBooks.Agree) }));
    }

    [Test]
    public async Task Asked_to_stop_it_has_not_ended()
    {
        await InFastForward("NZD");
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await TheStep().Run(First, new CancellationToken(canceled: true), CancellationToken.None), Is.EqualTo(new StepOutcome.StopAsked()));
    }

    [Test]
    public async Task Without_the_lock_on_the_business_date_it_is_told_to_try_again_later()
    {
        await InFastForward("NZD");
        await Closing().Start(First, CancellationToken.None);
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");

        Assert.That(await TheStep(Short).Run(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(new StepOutcome.TryAgainLater()));
    }

    [Test]
    public async Task For_a_date_that_another_run_has_closed_it_says_so()
    {
        await InFastForward("NZD");
        await Closing().Start(First, CancellationToken.None);
        await Closing().Finish(First, CancellationToken.None);

        StepOutcome? outcome = null;
        await Assert.ThatAsync(async () => outcome = await TheStep().Run(First, CancellationToken.None, CancellationToken.None), Throws.Nothing);

        Assert.That(outcome, Is.EqualTo(new StepOutcome.DateClosed()));
    }

    [Test]
    public async Task For_a_date_that_is_not_closing_it_throws()
    {
        await InFastForward("NZD");

        await Assert.ThatAsync(
            () => TheStep().Run(First, CancellationToken.None, CancellationToken.None), Throws.InvalidOperationException.With.Message.Contains("2027-03-01"));
    }

    private MakeDormantStep TheStep(TimeSpan? lockTimeout = null) => new(MakingDormant(lockTimeout));
}
