using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Protection;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Core.Ledger.Store;

namespace MyBank.Testing;

/// <summary>What Testing gives a test of the single customer view (PE7 R13): the reads of a core, composed with the protection rule of the hosts, or with one of the test's own.</summary>
public static class ProtectionFixtures
{
    /// <summary>The reads of the single customer views of a core.</summary>
    /// <param name="database">The test database.</param>
    /// <param name="rule">The protection rule of the core. None is that of the hosts.</param>
    /// <param name="lockTimeout">The lock time-out. None is the usual one.</param>
    public static SingleCustomerViewReading SingleCustomerViews(this TestDatabase database, IProtectionRule? rule = null, TimeSpan? lockTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        return new SingleCustomerViewReading(LedgerStore.Transactions(database.Core, lockTimeout), new CustomersWithAccountsReading(), rule ?? new DepositorCompensationScheme());
    }
}
