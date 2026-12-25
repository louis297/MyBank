using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Interest.Payments;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Reads;

/// <summary>The operator routes that read the interest of an account (PE2 R33), which are part of <see cref="OperatorRoutes.Table"/>. None changes anything.</summary>
internal static class ReadRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R27 to R29: what an account has accrued, the accruals that it is the sum of, and what was paid.
        new("GET", "/operator/core/accounts/{accountNumber}/interest", [], ReadInterest),
        new("GET", "/operator/core/accounts/{accountNumber}/accruals/{fromBusinessDate}", [], ReadAccruals),
        new("GET", "/operator/core/accounts/{accountNumber}/interest-payments/{afterInterestPaymentId}", [], ReadPayments),
    ];

    private static OperatorAnswer.Result UnknownAccount => new(new { outcome = "unknownAccount" });

    private static async Task<OperatorAnswer> ReadInterest(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountInPathProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        return await request.Services.GetRequiredService<InterestReading>().Read(account!, cancellationToken) is { } its
            ? new OperatorAnswer.Result(new InterestBody(
                "found", its.Number.Value, its.Product?.Value, AmountBody.Of(its.Accrued), AmountBody.Of(its.Rounded), its.AccruedThrough?.ToString()))
            : UnknownAccount;
    }

    private static async Task<OperatorAnswer> ReadAccruals(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountInPathProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.DateInPathProblem(request, out var from) is { } ofTheDate)
        {
            return ofTheDate;
        }

        return await request.Services.GetRequiredService<AccrualsReading>().Read(account!, from, cancellationToken) is { } page
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = page.Number.Value,
                accruals = page.Accruals.Select(its => new
                {
                    businessDate = its.Date.ToString(),
                    amount = AmountBody.Of(its.Amount),
                    balance = AmountBody.Of(its.Balance),
                    rateSetNumber = its.RateSet.Value,
                }),
                more = page.More,
            })
            : UnknownAccount;
    }

    private static async Task<OperatorAnswer> ReadPayments(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountInPathProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.IdInPathProblem(request, out var after) is { } ofTheId)
        {
            return ofTheId;
        }

        return await request.Services.GetRequiredService<InterestPaymentsReading>().Read(account!, after, cancellationToken) is { } page
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = page.Number.Value,
                interestPayments = page.Payments.Select(PaymentBody.Of),
                more = page.More,
            })
            : UnknownAccount;
    }

    /// <summary>The interest of an account on the wire. The product is left out for an account that has none, and the date when it has had no accrual.</summary>
    private sealed record InterestBody(
        string Outcome,
        string AccountNumber,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProductCode,
        AmountBody AccruedInterest,
        AmountBody RoundedAccruedInterest,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccruedThroughDate);
}
