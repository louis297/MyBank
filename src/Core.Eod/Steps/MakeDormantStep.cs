using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Steps;

/// <summary>
/// The dormancy step (PE5 R11): it makes dormant the accounts that no customer has used for the dormancy period of their product. It books to no account, and no
/// step of interest reads the state that it writes. Its place is before the proof step, so that the proof run of the date is made over the states as the date
/// leaves them.
/// </summary>
public sealed class MakeDormantStep(MakingDormant making) : IEodStep
{
    /// <summary>The name of the step.</summary>
    public static readonly StepName Called = StepName.Of("makeDormant");

    public StepName Name => Called;

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        await making.MakeDormant(date, stopAsked, cancellationToken) switch
        {
            MakeDormantOutcome.MadeDormant made => new StepOutcome.Ended(StepCount.Of(made.Count)),
            MakeDormantOutcome.Stopped => new StepOutcome.StopAsked(),
            MakeDormantOutcome.TryAgainLater => new StepOutcome.TryAgainLater(),
            MakeDormantOutcome.NotClosing { Reason: NotClosingReason.Closed } => new StepOutcome.DateClosed(),
            var other => throw new InvalidOperationException($"The unused accounts could not be made dormant for the close of {date}: {other}."),
        };
}
