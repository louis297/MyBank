using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>What a request to set tax data asks for (PE4 R13), and what a repeat is compared by.</summary>
/// <param name="Customer">The customer.</param>
/// <param name="HoldsFrom">The business date from which it is to hold.</param>
/// <param name="TaxData">The tax data. Its tax number is one that the tax rule has read.</param>
public sealed record TaxDataChange(CustomerNumber Customer, BusinessDate HoldsFrom, TaxData TaxData);
