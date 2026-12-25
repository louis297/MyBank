using MyBank.Platform;

namespace MyBank.Core.Eod.Store;

/// <summary>
/// The contexts of the store of Core.Eod, made through Platform (PE3 R4) over the module connection string of the new core. The runner of its
/// module transactions is the ledger's (CL1 R3).
/// </summary>
public static class EodStore
{
    /// <summary>Contexts that are alone, for a read that needs no transaction.</summary>
    public static ModuleContexts<EodDbContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new EodDbContext(options), lockTimeout);

    /// <summary>A context in a module transaction of the new core.</summary>
    public static EodDbContext EodContext(this ModuleTransaction transaction) =>
        transaction.Context<EodDbContext>(options => new EodDbContext(options));
}
