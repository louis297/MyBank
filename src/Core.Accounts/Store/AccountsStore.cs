using MyBank.Platform;

namespace MyBank.Core.Accounts.Store;

/// <summary>
/// The contexts of the store of Core.Accounts, made through Platform (CL2 R4) over the module connection string of the new core. The runner
/// of its module transactions is the ledger's (CL1 R3).
/// </summary>
public static class AccountsStore
{
    /// <summary>Contexts that are alone, for a read that needs no transaction.</summary>
    public static ModuleContexts<AccountsDbContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new AccountsDbContext(options), lockTimeout);

    /// <summary>A context in a module transaction of the new core.</summary>
    public static AccountsDbContext AccountsContext(this ModuleTransaction transaction) =>
        transaction.Context<AccountsDbContext>(options => new AccountsDbContext(options));
}
