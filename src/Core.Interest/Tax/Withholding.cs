using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax;

/// <summary>A withholding (PE4 R15): the record of the tax of one interest payment.</summary>
/// <param name="Treatment">How the customer was taxed.</param>
/// <param name="Rate">The tax rate, or null when the customer was exempt.</param>
/// <param name="Tax">The tax. It may be zero.</param>
/// <param name="Posting">The posting of the tax, or null when the tax is zero.</param>
/// <param name="TaxData">The number of the tax data record of the customer that held, or null when none did.</param>
public sealed record Withholding(Treatment Treatment, TaxRate? Rate, Money Tax, PostingId? Posting, TaxDataNumber? TaxData)
{
    /// <summary>The withholding of a row.</summary>
    public static Withholding Of(WithholdingRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new(
            row.Treatment, row.Rate is { } rate ? TaxRate.Of(rate) : null, row.Amount, row.PostingId is { } posting ? PostingId.Of(posting) : null,
            row.TaxDataNumber is { } number ? TaxDataNumber.Of(number) : null);
    }
}
