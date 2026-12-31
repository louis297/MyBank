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
    public static GlAccountNumber GlAccountNumber() => Core.Ledger.Domain.GlAccountNumber.Of($"T-{Unique()}");

    /// <summary>A posting reference that no other test has.</summary>
    public static PostingReference PostingReference() => Core.Ledger.Domain.PostingReference.Of($"T-{Unique()}");

    /// <summary>Opens a GL account of the test's own, in a ledger currency of the test database, and gives its number.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="type">The type.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="hasSubledger">Whether accounts are to stand under it.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    /// <param name="as">Its number. None is one that no other test has.</param>
    public static async Task<GlAccountNumber> OpenGlAccount(
        this TestDatabase database, GlAccountType type, Currency currency, bool hasSubledger = false, TimeProvider? clock = null, GlAccountNumber? @as = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        var (number, time) = (@as ?? GlAccountNumber(), clock ?? TimeProvider.System);
        var opening = new GlAccountOpening(LedgerStore.Transactions(database.Core), new BusinessDateTaking(Calendar, time), time, NullLogger<GlAccountOpening>.Instance);
        var content = new GlAccountContent(GlAccountName.Of($"{type} of a test"), type, currency, hasSubledger);
        return await opening.Open(number, content, Fixture, CancellationToken.None) is var outcome and not OpenGlAccountOutcome.Opened
            ? throw new InvalidOperationException($"The GL account {number} was not opened: {outcome}.")
            : number;
    }

    /// <summary>Makes a currency a ledger currency of the test database.</summary>
    internal static async Task KeepCurrency(this TestDatabase database, Currency currency, TimeProvider? clock)
    {
        var time = clock ?? TimeProvider.System;
        var keeping = new CurrencyKeeping(LedgerStore.Transactions(database.Core), new BusinessDateTaking(Calendar, time), time, NullLogger<CurrencyKeeping>.Instance);
        if (await keeping.Keep(currency, Fixture, CancellationToken.None) is var outcome and not KeepCurrencyOutcome.Kept)
        {
            throw new InvalidOperationException($"The ledger currency {currency.Code} was not added: {outcome}.");
        }
    }

    private static string Unique() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
}
