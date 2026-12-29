using MyBank.Core.Eod.Domain;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Steps;

/// <summary>
/// The accrual step (PE2 R21): a day's interest for every account that earns interest, by what the account holds at the close of the date. So its place is
/// after every step that books to an account, and before the proof step. A step that a later item adds keeps to that.
/// </summary>
public sealed class AccrueInterestStep(Accruing accruing) : IEodStep
{
    /// <summary>The name of the step.</summary>
    public static readonly StepName Called = StepName.Of("accrueInterest");

    public StepName Name => Called;

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        await accruing.Accrue(date, stopAsked, cancellationToken) switch
        {
            AccrueOutcome.Accrued accrued => new StepOutcome.Ended(StepCount.Of(accrued.Count)),
            AccrueOutcome.Stopped => new StepOutcome.StopAsked(),
            AccrueOutcome.TryAgainLater => new StepOutcome.TryAgainLater(),
            AccrueOutcome.NotClosing { Reason: NotClosingReason.Closed } => new StepOutcome.DateClosed(),
            var other => throw new InvalidOperationException($"The interest of {date} could not be accrued for its close: {other}."),
        };
}
