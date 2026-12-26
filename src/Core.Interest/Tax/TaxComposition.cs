using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Interest.Tax.Domain;

namespace MyBank.Core.Interest.Tax;

/// <summary>What <see cref="InterestComposition"/> adds of tax (PE4 R26).</summary>
internal static class TaxComposition
{
    /// <summary>Adds the one tax rule that the core has, which is New Zealand's, and the read of the tax data of many customers.</summary>
    public static IServiceCollection AddTax(this IServiceCollection services) => services
        .AddSingleton<ITaxRule, NewZealandTaxRule>()
        .AddSingleton<HeldTaxDataReading>();
}
