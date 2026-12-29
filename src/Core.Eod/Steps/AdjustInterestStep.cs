using MyBank.Core.Eod.Domain;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Steps;

/// <summary>
/// The adjustment step (PE6 R15): what the postings that were booked on the date with an earlier value date change of the interest of the days before it. Its place
/// is after the accrual step, so that every account that it adjusts has its accrual of the date, and an interest payment that is booked on the date holds none of
/// it. It books to no account.
/// </summary>
public sealed class AdjustInterestStep(Adjusting adjusting) : IEodStep
{
    /// <summary>The name of the step.</summary>
    public static readonly StepName Called = StepName.Of("adjustInterest");

    public StepName Name => Called;

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        await adjusting.Adjust(date, stopAsked, cancellationToken) switch
        {
            AdjustOutcome.Adjusted adjusted => new StepOutcome.Ended(StepCount.Of(adjusted.Count)),
            AdjustOutcome.Stopped => new StepOutcome.StopAsked(),
            AdjustOutcome.TryAgainLater => new StepOutcome.TryAgainLater(),
            AdjustOutcome.NotClosing { Reason: NotClosingReason.Closed } => new StepOutcome.DateClosed(),
            var other => throw new InvalidOperationException($"The interest of the days before {date} could not be adjusted for its close: {other}."),
        };
}
