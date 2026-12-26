using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Interest.Tax.Domain;

namespace MyBank.Core.Interest.Tax;

/// <summary>What <see cref="InterestComposition"/> adds of tax (PE4 R26).</summary>
internal static class TaxComposition
{
    /// <summary>Adds the one tax rule that the core has, which is New Zealand's, the read of the tax data of many customers, and what works out by the two what is withheld.</summary>
    public static IServiceCollection AddTax(this IServiceCollection services) => services
        .AddSingleton<ITaxRule, NewZealandTaxRule>()
        .AddSingleton<HeldTaxDataReading>()
        .AddSingleton<TaxAssessing>();
}
