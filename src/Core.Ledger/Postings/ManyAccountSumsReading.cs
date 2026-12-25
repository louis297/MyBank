using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>An account whose lines are to be added up, and the currency in which it is kept.</summary>
public sealed record KeptAccount(AccountId Account, Currency Currency);

/// <summary>
/// The read of the sums of many accounts by value date, as the books stand (PE6 R5, ADR 0001 point 20). It takes no lock and changes nothing, and does not ask
/// whether an account exists. The ledger keeps no figure for it: each answer is added up from the posting lines.
/// </summary>
public sealed class ManyAccountSumsReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The largest number of accounts of one read.</summary>
    public const int MostAccounts = 1_000;

    /// <summary>For each of the accounts, its sums up to the value date and those of each later value date.</summary>
    /// <param name="accounts">From 1 to <see cref="MostAccounts"/> accounts, in ascending order of their ids. A line of one in another currency than the one given is a fault.</param>
    /// <param name="upTo">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountSumsByValueDate>> Read(IReadOnlyList<KeptAccount> accounts, BusinessDate upTo, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, accounts, upTo, cancellationToken);
    }

    /// <summary>The same, read in the module transaction of the caller.</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="accounts">From 1 to <see cref="MostAccounts"/> accounts, in ascending order of their ids. A line of one in another currency than the one given is a fault.</param>
    /// <param name="upTo">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountSumsByValueDate>> Read(
        ModuleTransaction transaction, IReadOnlyList<KeptAccount> accounts, BusinessDate upTo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.LedgerContext();
        return await Read(context, accounts, upTo, cancellationToken);
    }

    /// <summary>
    /// It is one statement, so that every sum is of one moment. The lines of each account are found by the index of an account and its line numbers, and the
    /// value date of each by the key of its posting.
    /// </summary>
    private static async Task<IReadOnlyList<AccountSumsByValueDate>> Read(
        LedgerDbContext context, IReadOnlyList<KeptAccount> accounts, BusinessDate upTo, CancellationToken cancellationToken)
    {
        var ids = IdsOf(accounts);
        var sums = await (
            from line in context.PostingLines
            where line.AccountId != null && ids.Contains(line.AccountId.Value)
            join posting in context.Postings on line.PostingId equals posting.PostingId
            group new { line.Side, Amount = EF.Property<decimal>(line, "_amount") }
                by new { line.AccountId, Later = posting.ValueDate > upTo ? (BusinessDate?)posting.ValueDate : null, line.Currency } into lines
            select new
            {
                lines.Key.AccountId,
                lines.Key.Later,
                lines.Key.Currency,
                Debits = lines.Sum(line => line.Side == Side.Debit ? line.Amount : 0m),
                Credits = lines.Sum(line => line.Side == Side.Credit ? line.Amount : 0m),
            }).ToListAsync(cancellationToken);
        var sumsOf = sums.ToLookup(its => its.AccountId!.Value);
        return
        [
            .. accounts.Select(its =>
            {
                var ofIt = sumsOf[its.Account.Value].ToList();
                if (ofIt.Find(of => of.Currency != its.Currency) is { } another)
                {
                    throw new InvalidOperationException($"The account {its.Account} has a line in {another.Currency}, and is kept in {its.Currency}.");
                }

                AccountSums Sums(decimal debits, decimal credits) => AccountSums.Of(Money.Of(debits, its.Currency), Money.Of(credits, its.Currency));
                var before = ofIt.Find(of => of.Later is null);
                return new AccountSumsByValueDate(
                    its.Account,
                    Sums(before?.Debits ?? 0m, before?.Credits ?? 0m),
                    [.. ofIt.Where(of => of.Later is not null).OrderBy(of => of.Later).Select(of => new ValueDateSums(of.Later!.Value, Sums(of.Debits, of.Credits)))]);
            }),
        ];
    }

    private static List<long> IdsOf(IReadOnlyList<KeptAccount> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        if (accounts.Count is < 1 or > MostAccounts)
        {
            throw new ArgumentException($"The sums of 1 to {MostAccounts} accounts are read at once, not of {accounts.Count}.", nameof(accounts));
        }

        var ids = accounts.Select(its => its.Account.Value).ToList();
        return ids.Zip(ids.Skip(1)).All(pair => pair.First < pair.Second)
            ? ids
            : throw new ArgumentException("The accounts are given in ascending order of their ids, each once.", nameof(accounts));
    }
}
