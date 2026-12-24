using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// What Testing gives a test of the ledger (CL3 R27): the ledger currencies of a test database, and GL accounts and posting references
/// that no other test has. Everything is done by the ledger's own use cases, as the module login: no fixture writes a row itself.
/// </summary>
public static class LedgerFixtures
{
    /// <summary>The ledger currencies of the shared test database of a run: every currency that the system can represent.</summary>
    public static readonly IReadOnlyList<Currency> SharedCurrencies = [.. new[] { "NZD", "USD", "JPY", "KWD" }.Select(Currency.FromCode)];

    private static readonly BankCalendar Calendar = new(FirstBusinessDate.Zone, EodStartTime.Midnight);
    private static readonly AskedBy Fixture = AskedBy.Of(FirstBusinessDate.SetBy);

    /// <summary>A GL account number that no other test has.</summary>
    public static GlAccountNumber GlAccountNumber() =>
        throw new NotImplementedException();

    /// <summary>A posting reference that no other test has.</summary>
    public static PostingReference PostingReference() =>
        throw new NotImplementedException();

    /// <summary>Opens a GL account of the test's own, in a ledger currency of the test database, and gives its number.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="type">The type.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="hasSubledger">Whether accounts are to stand under it.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static Task<GlAccountNumber> OpenGlAccount(
        this TestDatabase database, GlAccountType type, Currency currency, bool hasSubledger = false, TimeProvider? clock = null) =>
        throw new NotImplementedException();
}
