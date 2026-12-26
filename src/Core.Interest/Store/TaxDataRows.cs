using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;

namespace MyBank.Core.Interest.Store;

/// <summary>What a row of <c>core.CustomerTaxData</c> says, in the types of the domain.</summary>
internal static class TaxDataRows
{
    public static TaxData TaxData(this CustomerTaxDataRecord row) =>
        new(row.TaxNumber is { } number ? TaxNumber.Of(number) : null, row.ChosenRate is { } rate ? TaxRate.Of(rate) : null, row.Exempt);

    public static CustomerTaxData TaxDataRecord(this CustomerTaxDataRecord row) =>
        new(TaxDataNumber.Of(row.TaxDataNumber), row.HoldsFrom, row.TaxData(), row.SetOn, row.SetBy, row.SetAt);

    /// <summary>What the request that wrote the row asked for.</summary>
    public static TaxDataChange Change(this CustomerTaxDataRecord row) => new(CustomerNumber.Of(row.CustomerNumber), row.HoldsFrom, row.TaxData());

    /// <summary>When each of the rows, which are of one customer, begins to hold.</summary>
    public static IEnumerable<TaxDataStart> Starts(this IEnumerable<CustomerTaxDataRecord> rows) => rows.Select(row => new TaxDataStart(TaxDataNumber.Of(row.TaxDataNumber), row.HoldsFrom));
}
