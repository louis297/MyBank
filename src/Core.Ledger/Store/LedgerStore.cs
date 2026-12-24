using MyBank.Platform;

namespace MyBank.Core.Ledger.Store;

/// <summary>The contexts of the ledger's store, made through Platform (CL1 R7).</summary>
public static class LedgerStore
{
    /// <summary>The name of the module connection string of the new core.</summary>
    public const string ConnectionStringName = "Core";

    /// <summary>Contexts that are alone, for a read that needs no transaction.</summary>
    public static ModuleContexts<LedgerDbContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new LedgerDbContext(options), lockTimeout);

    /// <summary>The runner of the module transactions of the new core (CL1 R3), which every core project uses.</summary>
    public static ModuleTransactions Transactions(string connectionString, TimeSpan? lockTimeout = null) => new(connectionString, lockTimeout);

    /// <summary>A context in a module transaction of the new core.</summary>
    public static LedgerDbContext LedgerContext(this ModuleTransaction transaction) =>
        transaction.Context<LedgerDbContext>(options => new LedgerDbContext(options));
}
