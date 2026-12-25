using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>
/// The reads of the back-dated lines of a business date (PE6 R4, ADR 0008 point 35). A back-dated line names an account, and its posting was booked on the
/// date and has an earlier value date: a reversal of an old posting is one like any other. They take no lock and change nothing, and ask nothing of the date.
/// </summary>
public sealed class BackDatedLinesReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The largest size of a page.</summary>
    public const int LargestPage = 1_000;

    /// <summary>
    /// The accounts after an account id that a back-dated line of the date names, in the ascending order of their ids, each with those lines added up. Fewer
    /// than the size means that there are no more.
    /// </summary>
    /// <param name="date">The business date on which the lines were booked.</param>
    /// <param name="after">The account id to read after, or null to read from the first.</param>
    /// <param name="size">How many accounts are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<BackDatedLines>> Read(BusinessDate date, AccountId? after, int size, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, date, after, size, cancellationToken);
    }

    /// <summary>The same, read in the module transaction of the caller.</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="date">The business date on which the lines were booked.</param>
    /// <param name="after">The account id to read after, or null to read from the first.</param>
    /// <param name="size">How many accounts are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<BackDatedLines>> Read(ModuleTransaction transaction, BusinessDate date, AccountId? after, int size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.LedgerContext();
        return await Read(context, date, after, size, cancellationToken);
    }

    /// <summary>Whether a back-dated line of the date names the account.</summary>
    /// <param name="date">The business date on which the line was booked.</param>
    /// <param name="account">The account. An id that no account has is named by none.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<bool> Any(BusinessDate date, AccountId account, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Any(context, date, account, cancellationToken);
    }

    /// <summary>The same, read in the module transaction of the caller.</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="date">The business date on which the line was booked.</param>
    /// <param name="account">The account. An id that no account has is named by none.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<bool> Any(ModuleTransaction transaction, BusinessDate date, AccountId account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.LedgerContext();
        return await Any(context, date, account, cancellationToken);
    }

    private static Task<IReadOnlyList<BackDatedLines>> Read(LedgerDbContext context, BusinessDate date, AccountId? after, int size, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    private static Task<bool> Any(LedgerDbContext context, BusinessDate date, AccountId account, CancellationToken cancellationToken) => throw new NotImplementedException();
}
