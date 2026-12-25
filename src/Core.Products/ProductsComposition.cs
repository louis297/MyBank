using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;

namespace MyBank.Core.Products;

/// <summary>
/// What a host adds of products (PE1 R22), after the ledger and before the accounts: the runner of module transactions, the taking of the
/// business date and the read of the chart are the ledger's. The host registers the clock.
/// </summary>
public static class ProductsComposition
{
    /// <summary>
    /// Adds the store of Core.Products, over the module connection string of the new core; the day counts of the new core; the reads of products;
    /// and the reads of the rates on a business date. The host has checked its settings.
    /// </summary>
    public static IServiceCollection AddProducts(this IServiceCollection services, IConfiguration configuration) => services
        .AddSingleton(_ => ProductsStore.Contexts(configuration.GetConnectionString(LedgerStore.ConnectionStringName) ?? string.Empty))
        .AddSingleton(DayCounts.OfTheNewCore)
        .AddSingleton<ProductReading>()
        .AddSingleton<RatesReading>();
}
