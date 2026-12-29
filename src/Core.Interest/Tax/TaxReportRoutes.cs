using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Tax;

/// <summary>The operator routes of the tax report (PE4 R25), which are part of <see cref="OperatorRoutes.Table"/>. They change nothing.</summary>
internal static class TaxReportRoutes
{
    private const string Path = "/operator/core/tax-reports/{currency}/{firstMonth}/{lastMonth}";

    private static readonly OperatorAnswer.Result UnknownCurrency = new(new { outcome = "unknownCurrency" });
    private static readonly OperatorAnswer.Result UnknownAccount = new(new { outcome = "unknownAccount" });

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R21: the interest and the tax of up to twelve months, against what the GL has booked of it.
        new("GET", Path, [], Read),

        // R22: what each account was paid in them.
        new("GET", $"{Path}/lines/{{afterAccountNumber}}", [], ReadLines),
    ];

    private static async Task<OperatorAnswer> Read(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.CurrencyInPathProblem(request, out var currency) is { } problem)
        {
            return problem;
        }

        if (RouteValues.PeriodInPathProblem(request, out var period) is { } ofThePeriod)
        {
            return ofThePeriod;
        }

        return await request.Services.GetRequiredService<TaxReportReading>().Read(currency!, period!, cancellationToken) is { } report
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                currency = report.Currency.Code,
                firstDate = report.Period.First.ToString(),
                lastDate = report.Period.Last.ToString(),
                periodClosed = report.PeriodClosed,
                interest = AmountBody.Of(report.Interest),
                taxWithheld = AmountBody.Of(report.TaxWithheld),
                exemptInterest = AmountBody.Of(report.ExemptInterest),
                interestPayments = report.InterestPayments,
                lines = report.Lines,
                glAccounts = report.GlAccounts.Select(its => new
                {
                    glAccountNumber = its.GlAccount.Value,
                    taxCredits = AmountBody.Of(its.Credits),
                    taxDebits = AmountBody.Of(its.Debits),
                }),
                taxInGl = AmountBody.Of(report.TaxInGl),
                difference = AmountBody.Of(report.Difference),
                tax = report.Agrees ? "agree" : "differ",
            })
            : UnknownCurrency;
    }

    private static async Task<OperatorAnswer> ReadLines(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.CurrencyInPathProblem(request, out var currency) is { } problem)
        {
            return problem;
        }

        if (RouteValues.PeriodInPathProblem(request, out var period) is { } ofThePeriod)
        {
            return ofThePeriod;
        }

        if (RouteValues.AccountToReadAfterProblem(request, out var after) is { } ofTheAccount)
        {
            return ofTheAccount;
        }

        return await request.Services.GetRequiredService<TaxReportLinesReading>().Read(currency!, period!, after, cancellationToken) switch
        {
            TaxReportLinesAnswer.Found { Page: var page } => new OperatorAnswer.Result(new
            {
                outcome = "found",
                currency = currency!.Code,
                firstDate = period!.First.ToString(),
                lastDate = period.Last.ToString(),
                lines = page.Lines.Select(LineBody.Of),
                more = page.More,
            }),
            TaxReportLinesAnswer.UnknownCurrency => UnknownCurrency,
            TaxReportLinesAnswer.UnknownAccount => UnknownAccount,
            var answer => throw new InvalidOperationException($"The read of the lines of a tax report gave {answer}."),
        };
    }

    /// <summary>A line of a tax report on the wire.</summary>
    private sealed record LineBody(
        string AccountNumber,
        string CustomerNumber,
        string CustomerKind,
        string CustomerName,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TaxNumber,
        AmountBody Interest,
        AmountBody TaxWithheld,
        AmountBody ExemptInterest,
        int InterestPayments,
        string LastPaidDate,
        string Treatment,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rate)
    {
        public static LineBody Of(TaxReportLine line) => new(
            line.Account.Value,
            line.Customer.Number.Value,
            line.Customer.Kind.Word(),
            line.Customer.Name.Value,
            line.TaxNumber?.Value,
            AmountBody.Of(line.Interest),
            AmountBody.Of(line.TaxWithheld),
            AmountBody.Of(line.ExemptInterest),
            line.InterestPayments,
            line.LastPaidOn.ToString(),
            line.Treatment.Word(),
            line.Rate?.ToString());
    }
}
