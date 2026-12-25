using MyBank.Core.Eod.Domain;
using MyBank.Core.Interest.Accruals;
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

    public Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) => throw new NotImplementedException($"{accruing}");
}
