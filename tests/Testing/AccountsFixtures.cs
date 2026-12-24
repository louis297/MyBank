using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// What Testing gives a test of customers and accounts (CL2 R18): request ids that no other test has, and customers and accounts of the
/// test's own. Everything is done by the use cases of Core.Accounts, as the module login: no fixture writes a row itself. On the shared
/// test database the numbers depend on what other tests opened, so a test there asserts none.
/// </summary>
public static class AccountsFixtures
{
    /// <summary>A request id that no other test has.</summary>
    public static RequestId RequestId() => throw new NotImplementedException();

    /// <summary>Opens a customer of the test's own, and gives its number.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="content">Its kind and its name. None is a person of the fixture's.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static Task<CustomerNumber> OpenCustomer(this TestDatabase database, CustomerContent? content = null, TimeProvider? clock = null) =>
        throw new NotImplementedException();

    /// <summary>Opens an account of the test's own, with the account number rule as the hosts compose it, and gives its number.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="currency">Its currency, a ledger currency of the test database.</param>
    /// <param name="customer">Its customer. None is a customer that the fixture opens.</param>
    /// <param name="under">The GL account that it stands under. None is a liability with a subledger that the fixture opens in the currency.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static Task<AccountNumber> OpenAccount(
        this TestDatabase database, Currency currency, CustomerNumber? customer = null, GlAccountNumber? under = null, TimeProvider? clock = null) =>
        throw new NotImplementedException();
}
