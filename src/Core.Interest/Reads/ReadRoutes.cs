using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.WriteOffs;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Reads;

/// <summary>The operator routes that read the interest of an account (PE2 R33, PE6 R27), which are part of <see cref="OperatorRoutes.Table"/>. None changes anything.</summary>
internal static class ReadRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R27 to R29: what an account has accrued, the accruals that it is the sum of, and what was paid.
        new("GET", "/operator/core/accounts/{accountNumber}/interest", [], ReadInterest),
        new("GET", "/operator/core/accounts/{accountNumber}/accruals/{fromBusinessDate}", [], ReadAccruals),
        new("GET", "/operator/core/accounts/{accountNumber}/interest-payments/{afterInterestPaymentId}", [], ReadPayments),

        // PE6 R21 to R23: what back-dated postings changed of it, day by day, and what was written off.
        new("GET", "/operator/core/accounts/{accountNumber}/interest-adjustments/{fromBusinessDate}", [], ReadAdjustments),
        new("GET", "/operator/core/accounts/{accountNumber}/interest-adjustments/{businessDate}/days/{fromDate}", [], ReadAdjustedDays),
        new("GET", "/operator/core/accounts/{accountNumber}/interest-write-offs/{afterInterestWriteOffId}", [], ReadWriteOffs),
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
                "found",
                its.Number.Value,
                its.Product?.Value,
                AmountBody.Of(its.Accrued),
                AmountBody.Of(its.Rounded),
                its.AccruedThrough?.ToString(),
                its.Opening is { } opening ? AmountBody.Of(opening.Accrued) : null,
                its.Opening?.AsAt.ToString()))
            : UnknownAccount;
    }

    private static async Task<OperatorAnswer> ReadAccruals(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountInPathProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.DateInPathProblem(request, RouteValues.FromBusinessDateField, out var from) is { } ofTheDate)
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

        if (RouteValues.IdInPathProblem(request, RouteValues.AfterInterestPaymentIdField, "interest payment", out var after) is { } ofTheId)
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

    private static async Task<OperatorAnswer> ReadAdjustments(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountInPathProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.DateInPathProblem(request, RouteValues.FromBusinessDateField, out var from) is { } ofTheDate)
        {
            return ofTheDate;
        }

        return await request.Services.GetRequiredService<InterestAdjustmentsReading>().Read(account!, from, cancellationToken) is { } page
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = page.Number.Value,
                interestAdjustments = page.Adjustments.Select(its => new
                {
                    businessDate = its.Date.ToString(),
                    amount = AmountBody.Of(its.Amount),
                    firstValueDate = its.FirstValueDate.ToString(),
                }),
                more = page.More,
            })
            : UnknownAccount;
    }

    private static async Task<OperatorAnswer> ReadAdjustedDays(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountInPathProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.DateInPathProblem(request, RouteValues.BusinessDateField, out var businessDate) is { } ofTheBusinessDate)
        {
            return ofTheBusinessDate;
        }

        if (RouteValues.DateInPathProblem(request, RouteValues.FromDateField, out var from) is { } ofTheDate)
        {
            return ofTheDate;
        }

        return await request.Services.GetRequiredService<AdjustedDaysReading>().Read(account!, businessDate, from, cancellationToken) switch
        {
            AdjustedDaysAnswer.Page page => new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = page.Number.Value,
                businessDate = page.BusinessDate.ToString(),
                days = page.Days.Select(its => new
                {
                    date = its.Date.ToString(),
                    balanceBefore = AmountBody.Of(its.BalanceBefore),
                    balanceAfter = AmountBody.Of(its.BalanceAfter),
                    rateSetNumber = its.RateSet.Value,
                    amount = AmountBody.Of(its.Amount),
                }),
                more = page.More,
            }),
            AdjustedDaysAnswer.NoAdjustment => new OperatorAnswer.Result(new { outcome = "noAdjustment" }),
            _ => UnknownAccount,
        };
    }

    private static async Task<OperatorAnswer> ReadWriteOffs(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.AccountInPathProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.IdInPathProblem(request, RouteValues.AfterInterestWriteOffIdField, "interest write-off", out var after) is { } ofTheId)
        {
            return ofTheId;
        }

        return await request.Services.GetRequiredService<InterestWriteOffsReading>().Read(account!, after, cancellationToken) is { } page
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = page.Number.Value,
                interestWriteOffs = page.WriteOffs.Select(WriteOffBody.Of),
                more = page.More,
            })
            : UnknownAccount;
    }

    /// <summary>
    /// The interest of an account on the wire. The product is left out for an account that has none, the date when it has had no accrual, and the last two for an
    /// account that has no opening accrued interest.
    /// </summary>
    private sealed record InterestBody(
        string Outcome,
        string AccountNumber,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProductCode,
        AmountBody AccruedInterest,
        AmountBody RoundedAccruedInterest,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccruedThroughDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? OpeningAccruedInterest,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OpeningAsAtDate);
}
