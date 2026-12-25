using MyBank.Platform;

namespace MyBank.Core.Interest.Store;

/// <summary>
/// The contexts of the store of Core.Interest, made through Platform (PE2 R7) over the module connection string of the new core. The runner of its
/// module transactions is the ledger's (CL1 R3).
/// </summary>
public static class InterestStore
{
    /// <summary>Contexts that are alone, for a read that needs no transaction.</summary>
    public static ModuleContexts<InterestDbContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new InterestDbContext(options), lockTimeout);

    /// <summary>A context in a module transaction of the new core.</summary>
    public static InterestDbContext InterestContext(this ModuleTransaction transaction) =>
        transaction.Context<InterestDbContext>(options => new InterestDbContext(options));
}
