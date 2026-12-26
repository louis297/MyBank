using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>
/// The read of the lines of every account, added up (CL6 R6, PE5 R7, ADR 0001 point 20). It takes no lock and changes nothing. It does not ask
/// whether an account exists, or which GL account it stands under.
/// </summary>
public sealed class AccountTotalsReading
{
    /// <summary>
    /// One entry for each account and GL account that some line names together, by the account ids and then by the GL account numbers. It is
    /// read in one statement, over every line that has been recorded.
    /// </summary>
    /// <param name="transaction">A module transaction. In a picture the read is part of it.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountTotal>> Read(ModuleTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.LedgerContext();
        var totals = await (
            from line in context.PostingLines
            where line.AccountId != null
            join account in context.GlAccounts on line.GlAccountId equals account.GlAccountId
            join posting in context.Postings on line.PostingId equals posting.PostingId
            group new
            {
                line.Side,
                Amount = EF.Property<decimal>(line, "_amount"),
                line.LineNumber,
                MovedOn = posting.PostingKind == PostingKind.Movement && posting.ReversesPostingId == null ? (BusinessDate?)posting.BookingDate : null,
            } by new { line.AccountId, account.GlAccountNumber, account.Currency } into lines
            orderby lines.Key.AccountId, lines.Key.GlAccountNumber
            select new
            {
                lines.Key,
                Debits = lines.Sum(line => line.Side == Side.Debit ? line.Amount : 0m),
                Credits = lines.Sum(line => line.Side == Side.Credit ? line.Amount : 0m),
                Count = lines.LongCount(),
                Last = lines.Max(line => line.LineNumber),
                LastMovement = lines.Max(line => line.MovedOn),
            }).ToListAsync(cancellationToken);
        return totals.ConvertAll(its => new AccountTotal(
            AccountId.Of(its.Key.AccountId!.Value),
            GlAccountNumber.Of(its.Key.GlAccountNumber),
            Money.Of(its.Debits, its.Key.Currency),
            Money.Of(its.Credits, its.Key.Currency),
            its.Count,
            LineNumber.Of(its.Last!.Value),
            its.LastMovement));
    }
}
