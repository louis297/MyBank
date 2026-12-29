using Microsoft.EntityFrameworkCore;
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

    /// <summary>Those of the accounts that a back-dated line of the date names, in the ascending order of their ids, each with those lines added up.</summary>
    /// <param name="transaction">The module transaction of the caller, whose own writes it sees.</param>
    /// <param name="date">The business date on which the lines were booked.</param>
    /// <param name="accounts">The accounts, <see cref="LargestPage"/> at most. An id that no account has is named by none.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<BackDatedLines>> ReadOf(ModuleTransaction transaction, BusinessDate date, IReadOnlyCollection<AccountId> accounts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(accounts.Count, LargestPage, nameof(accounts));
        var ids = accounts.Select(account => account.Value).ToList();
        await using var context = transaction.LedgerContext();
        return await SumsOf(Of(context, date).Where(its => ids.Contains(its.AccountId)), date, cancellationToken);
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

    /// <summary>The accounts of the page and their sums are read in one statement, so that they are of one moment.</summary>
    private static async Task<IReadOnlyList<BackDatedLines>> Read(LedgerDbContext context, BusinessDate date, AccountId? after, int size, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, LargestPage);
        var above = after?.Value ?? 0;
        var lines = Of(context, date).Where(its => its.AccountId > above);
        var page = lines.Select(its => its.AccountId).Distinct().OrderBy(account => account).Take(size);
        return await SumsOf(lines.Where(its => page.Contains(its.AccountId)), date, cancellationToken);
    }

    /// <summary>The lines added up, for each account and value date, in one statement.</summary>
    private static async Task<IReadOnlyList<BackDatedLines>> SumsOf(IQueryable<Line> lines, BusinessDate date, CancellationToken cancellationToken)
    {
        var sums = await lines
            .GroupBy(its => new { its.AccountId, its.ValueDate, its.Currency })
            .Select(of => new
            {
                of.Key.AccountId,
                of.Key.ValueDate,
                of.Key.Currency,
                Debits = of.Sum(its => its.Side == Side.Debit ? its.Amount : 0m),
                Credits = of.Sum(its => its.Side == Side.Credit ? its.Amount : 0m),
            })
            .OrderBy(its => its.AccountId)
            .ThenBy(its => its.ValueDate)
            .ToListAsync(cancellationToken);
        return
        [
            .. sums.GroupBy(its => its.AccountId).Select(of =>
            {
                var currency = of.First().Currency;
                return of.All(its => its.Currency == currency)
                    ? new BackDatedLines(
                        AccountId.Of(of.Key), [.. of.Select(its => new ValueDateSums(its.ValueDate, AccountSums.Of(Money.Of(its.Debits, currency), Money.Of(its.Credits, currency))))])
                    : throw new InvalidOperationException($"The account {of.Key} has back-dated lines of the business date {date} in more than one currency.");
            }),
        ];
    }

    private static Task<bool> Any(LedgerDbContext context, BusinessDate date, AccountId account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        return Of(context, date).AnyAsync(its => its.AccountId == account.Value, cancellationToken);
    }

    /// <summary>The back-dated lines of the date. Their postings are found by the index of the booking date and the value date, and the lines of each by its key.</summary>
    private static IQueryable<Line> Of(LedgerDbContext context, BusinessDate date) =>
        from posting in context.Postings
        where posting.BookingDate == date && posting.ValueDate < date
        join line in context.PostingLines on posting.PostingId equals line.PostingId
        where line.AccountId != null
        select new Line { AccountId = line.AccountId!.Value, ValueDate = posting.ValueDate, Side = line.Side, Currency = line.Currency, Amount = EF.Property<decimal>(line, "_amount") };

    /// <summary>What the reads take of a line and its posting.</summary>
    private sealed class Line
    {
        public required long AccountId { get; init; }

        public required BusinessDate ValueDate { get; init; }

        public required Side Side { get; init; }

        public required Currency Currency { get; init; }

        public required decimal Amount { get; init; }
    }
}
