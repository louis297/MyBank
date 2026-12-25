using MyBank.Platform;

namespace MyBank.Core.Products.Store;

/// <summary>
/// The contexts of the store of Core.Products, made through Platform (PE1 R5) over the module connection string of the new core. The runner
/// of its module transactions is the ledger's (CL1 R3).
/// </summary>
public static class ProductsStore
{
    /// <summary>Contexts that are alone, for a read that needs no transaction.</summary>
    public static ModuleContexts<ProductsDbContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new ProductsDbContext(options), lockTimeout);

    /// <summary>A context in a module transaction of the new core.</summary>
    public static ProductsDbContext ProductsContext(this ModuleTransaction transaction) =>
        transaction.Context<ProductsDbContext>(options => new ProductsDbContext(options));
}
