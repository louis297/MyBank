using Microsoft.EntityFrameworkCore;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Chart;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax;

/// <summary>An interest payment that a tax report counts, with its withholding, as a query of the store adds it up.</summary>
internal sealed class CountedPayment
{
    public required long InterestPaymentId { get; init; }

    public required long AccountId { get; init; }

    /// <summary>The money of the interest payment.</summary>
    public required decimal Interest { get; init; }

    /// <summary>The tax of its withholding.</summary>
    public required decimal Tax { get; init; }

    public required bool Exempt { get; init; }
}

/// <summary>What a tax report counts (PE4 R21), for the report and for its lines.</summary>
internal static class CountedPayments
{
    /// <summary>The interest payments in the currency that have a withholding and a business date in the period.</summary>
    public static IQueryable<CountedPayment> CountedIn(this InterestDbContext context, Currency currency, TaxPeriod period)
    {
        var (first, last) = (period.First, period.Last);
        return context.InterestPayments.AsNoTracking()
            .Where(payment => payment.Currency == currency && payment.BusinessDate >= first && payment.BusinessDate <= last)
            .Join(context.Withholdings.AsNoTracking(), payment => payment.InterestPaymentId, tax => tax.InterestPaymentId, (payment, tax) => new CountedPayment
            {
                InterestPaymentId = payment.InterestPaymentId,
                AccountId = payment.AccountId,
                Interest = EF.Property<decimal>(payment, "_amount"),
                Tax = EF.Property<decimal>(tax, "_amount"),
                Exempt = tax.Treatment == Treatment.Exempt,
            });
    }

    /// <summary>Whether the core keeps books in the currency. One that is a ledger currency stays one.</summary>
    public static async Task<bool> KeepsBooksIn(this ChartReading chart, Currency currency, CancellationToken cancellationToken) =>
        (await chart.Read(cancellationToken)).Currencies.Any(kept => kept.Currency == currency);
}
