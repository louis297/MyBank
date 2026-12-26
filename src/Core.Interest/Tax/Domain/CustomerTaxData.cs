using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>A tax data record of a customer (PE4 R12). The request id of its writing is told to nobody.</summary>
/// <param name="Number">Its number among those of its customer.</param>
/// <param name="HoldsFrom">The business date from which it holds.</param>
/// <param name="TaxData">What it holds.</param>
/// <param name="SetOn">The business date on which it was set.</param>
/// <param name="SetBy">The name of who set it.</param>
/// <param name="SetAt">The system time at which it was written.</param>
public sealed record CustomerTaxData(TaxDataNumber Number, BusinessDate HoldsFrom, TaxData TaxData, BusinessDate SetOn, string SetBy, DateTimeOffset SetAt);
