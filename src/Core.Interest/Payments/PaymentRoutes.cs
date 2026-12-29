using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Payments;

/// <summary>
/// The operator routes of interest payments (PE2 R33), which are part of <see cref="OperatorRoutes.Table"/>. The POST has no request id: it is harmless to
/// repeat by what it asks for.
/// </summary>
internal static class PaymentRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R25: has an account paid what it has accrued, on a day on which no interest is due.
        new("POST", "/operator/core/interest-payments", [new(RouteValues.AccountNumberField, required: true, OperatorFieldType.String)], PayOffCycle),
    ];

    private static async Task<OperatorAnswer> PayOffCycle(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        return await request.Services.GetRequiredService<PayingOffCycle>().Pay(account!, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            PayOffCycleOutcome.Paid paid => new OperatorAnswer.Result(new { outcome = "paid", interestPayment = PaymentBody.Of(paid.Payment) }),
            PayOffCycleOutcome.AlreadyPaid paid => new OperatorAnswer.Result(new { outcome = "alreadyPaid", interestPayment = PaymentBody.Of(paid.Payment) }),
            PayOffCycleOutcome.NothingToPay => new OperatorAnswer.Result(new { outcome = "nothingToPay" }),
            PayOffCycleOutcome.UnknownAccount => Refused("unknownAccount"),
            PayOffCycleOutcome.AccountClosed => Refused("accountClosed"),
            PayOffCycleOutcome.BackDatedToday its => new OperatorAnswer.Result(new { outcome = "refused", reason = "backDatedToday", businessDate = its.BusinessDate.ToString() }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static OperatorAnswer.Result Refused(string reason) => new(new { outcome = "refused", reason });
}
