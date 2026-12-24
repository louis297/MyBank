using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>The operator routes of the trial balance (CL6 R16), which are part of <see cref="OperatorRoutes.Table"/>. Neither changes anything.</summary>
internal static class TrialBalanceRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // CL6 R4 and R5: as the books stand, and as they stood at the close of a business date.
        new("GET", "/operator/core/trial-balance", [], AsTheBooksStand),
        new("GET", "/operator/core/trial-balance/closed-business-dates/{businessDate}", [], AtTheClose),
    ];

    private static async Task<OperatorAnswer> AsTheBooksStand(OperatorRequest request, CancellationToken cancellationToken) =>
        new OperatorAnswer.Result(TrialBalanceBody.Of(await request.Services.GetRequiredService<TrialBalanceReading>().AsTheBooksStand(cancellationToken), closed: null));

    private static async Task<OperatorAnswer> AtTheClose(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RouteValues.TryDate(request.Values[RouteValues.BusinessDateField], out var date))
        {
            return RouteValues.NoDate(RouteValues.InPath(RouteValues.BusinessDateField));
        }

        return new OperatorAnswer.Result(await request.Services.GetRequiredService<TrialBalanceReading>().AtTheCloseOf(date, cancellationToken) switch
        {
            TrialBalanceAnswer.Found found => TrialBalanceBody.Of(found.TrialBalance, date),
            TrialBalanceAnswer.UnknownBusinessDate => new { outcome = "unknownBusinessDate" },
            TrialBalanceAnswer.NotClosed not => new { outcome = "notClosed", businessDate = not.BusinessDate.ToString() },
            var answer => throw new InvalidOperationException($"The read of a trial balance gave {answer}."),
        });
    }

    /// <summary>The trial balance on the wire. The date is there for the one of a close.</summary>
    private sealed record TrialBalanceBody(
        string Outcome,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BusinessDate,
        bool Balanced,
        IEnumerable<CurrencyBody> Currencies)
    {
        public static TrialBalanceBody Of(TrialBalance balance, BusinessDate? closed) =>
            new("found", closed?.ToString(), balance.IsBalanced, balance.Currencies.Select(CurrencyBody.Of));
    }

    private sealed record CurrencyBody(
        string Currency, bool Balanced, AmountBody Debits, AmountBody Credits, AmountBody DebitBalances, AmountBody CreditBalances, IEnumerable<GlAccountBody> GlAccounts)
    {
        public static CurrencyBody Of(CurrencyTrialBalance its) => new(
            its.Currency.Code,
            its.IsBalanced,
            AmountBody.Of(its.Debits),
            AmountBody.Of(its.Credits),
            AmountBody.Of(its.DebitBalances),
            AmountBody.Of(its.CreditBalances),
            its.Rows.Select(GlAccountBody.Of));
    }

    private sealed record GlAccountBody(
        string GlAccountNumber, string Name, string GlAccountType, bool HasSubledger, AmountBody Debits, AmountBody Credits, AmountBody Balance, string BalanceSide)
    {
        public static GlAccountBody Of(TrialBalanceRow row) => new(
            row.Number.Value,
            row.Content.Name.Value,
            StoreWords.Of(row.Content.Type),
            row.Content.HasSubledger,
            AmountBody.Of(row.Debits),
            AmountBody.Of(row.Credits),
            AmountBody.Of(row.Balance),
            StoreWords.Of(row.BalanceSide));
    }
}
