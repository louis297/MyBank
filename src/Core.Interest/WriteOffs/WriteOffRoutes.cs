using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.WriteOffs;

/// <summary>
/// The operator route that writes accrued interest off (PE6 R27), which is part of <see cref="OperatorRoutes.Table"/>. It has no request id and no date, and its
/// amount is only compared with what there is to write off: it is harmless to repeat by what it asks for.
/// </summary>
internal static class WriteOffRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R20: gives up what an account has accrued below zero.
        new(
            "POST",
            "/operator/core/interest-write-offs",
            [
                new(RouteValues.AccountNumberField, required: true, OperatorFieldType.String),
                new(RouteValues.ExpectedAmountField, required: true, OperatorFieldType.Object),
                new(RouteValues.ReasonField, required: true, OperatorFieldType.String),
            ],
            WriteOff),
    ];

    private static async Task<OperatorAnswer> WriteOff(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.ExpectedAmountProblem(request, out var expected) is { } inAmount)
        {
            return inAmount;
        }

        if (!StatedReason.TryOf(RouteValues.TextOf(request, RouteValues.ReasonField), out var reason))
        {
            return RouteValues.NoReason();
        }

        return await request.Services.GetRequiredService<WritingOff>().WriteOff(account!, expected!, reason, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            WriteOffOutcome.WrittenOff its => new OperatorAnswer.Result(new { outcome = "writtenOff", interestWriteOff = WriteOffBody.Of(its.WriteOff) }),
            WriteOffOutcome.AlreadyWrittenOff its => new OperatorAnswer.Result(new { outcome = "alreadyWrittenOff", interestWriteOff = WriteOffBody.Of(its.WriteOff) }),
            WriteOffOutcome.NothingToWriteOff => new OperatorAnswer.Result(new { outcome = "nothingToWriteOff" }),
            WriteOffOutcome.UnknownAccount => Refused("unknownAccount"),
            WriteOffOutcome.AccountClosed => Refused("accountClosed"),
            WriteOffOutcome.NotTheExpectedAmount its => new OperatorAnswer.Result(
                new { outcome = "refused", reason = "notTheExpectedAmount", accruedInterest = AmountBody.Of(its.AccruedInterest), amount = AmountBody.Of(its.Amount) }),
            WriteOffOutcome.BackDatedToday its => new OperatorAnswer.Result(new { outcome = "refused", reason = "backDatedToday", businessDate = its.BusinessDate.ToString() }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static OperatorAnswer.Result Refused(string reason) => new(new { outcome = "refused", reason });
}
