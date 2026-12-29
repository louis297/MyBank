using MyBank.Core.Eod.Domain;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Steps;

/// <summary>
/// The pay step (PE2 R24): on the first day of a month it pays each account the interest that it has accrued. It comes before the accruals, so that what is
/// paid on a date is in the balance by which the date accrues.
/// </summary>
public sealed class PayInterestStep(Paying paying) : IEodStep
{
    /// <summary>The name of the step.</summary>
    public static readonly StepName Called = StepName.Of("payInterest");

    public StepName Name => Called;

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        await paying.Pay(date, stopAsked, cancellationToken) switch
        {
            PayOutcome.Paid paid => new StepOutcome.Ended(StepCount.Of(paid.Count)),
            PayOutcome.Stopped => new StepOutcome.StopAsked(),
            PayOutcome.TryAgainLater => new StepOutcome.TryAgainLater(),
            PayOutcome.NotClosing { Reason: NotClosingReason.Closed } => new StepOutcome.DateClosed(),
            var other => throw new InvalidOperationException($"The interest of {date} could not be paid for its close: {other}."),
        };
}
