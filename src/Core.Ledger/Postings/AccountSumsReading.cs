using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>What the read of the sums of an account up to a value date answers (CL4 R7).</summary>
public abstract record AccountSumsAnswer
{
    private AccountSumsAnswer()
    {
    }

    /// <summary>The two sums. Both are zero for an account that no such line names.</summary>
    public sealed record Found(AccountSums Sums) : AccountSumsAnswer;

    /// <summary>The core neither has the date of the close nor has had it.</summary>
    public sealed record UnknownBusinessDate : AccountSumsAnswer;

    /// <summary>The date of the close is the business date: it has not closed, so its postings may not all be there.</summary>
    public sealed record NotClosed(BusinessDate BusinessDate) : AccountSumsAnswer;

    /// <summary>The value date is after this date: the business date, or that of the close.</summary>
    public sealed record AfterBusinessDate(BusinessDate BusinessDate) : AccountSumsAnswer;
}

/// <summary>
/// The read of the sums of one account up to a value date (CL4 R7, ADR 0008 points 34 and 35). The ledger keeps no figure for it: each
/// answer is added up from the posting lines, and takes no lock. It does not ask whether the account exists.
/// </summary>
public sealed class AccountSumsReading(ModuleContexts<LedgerDbContext> contexts, BusinessDateReading dates)
{
    /// <summary>
    /// The sums as the books stand: over every line that has been recorded and counts from the value date or before. Each posting that
    /// counts from then changes them, a back-dated one too.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="currency">The currency in which it is kept. A line of the account in another is a fault.</param>
    /// <param name="valueDate">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AccountSumsAnswer> AsTheBooksStand(AccountId account, Currency currency, BusinessDate valueDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(currency);
        return (await dates.Picture(cancellationToken)).Current is { Date: var businessDate } && valueDate > businessDate
            ? new AccountSumsAnswer.AfterBusinessDate(businessDate)
            : await Sums(account, currency, valueDate, closed: null, cancellationToken);
    }

    /// <summary>
    /// The sums as the books stood at the close of a business date: over the lines of the postings that were booked on or before it too.
    /// They are the same whenever they are asked for: no later posting is booked on a date that has closed.
    /// </summary>
    /// <param name="date">The business date.</param>
    /// <param name="account">The account.</param>
    /// <param name="currency">The currency in which it is kept. A line of the account in another is a fault.</param>
    /// <param name="valueDate">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AccountSumsAnswer> AtTheCloseOf(BusinessDate date, AccountId account, Currency currency, BusinessDate valueDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(currency);
        return await dates.Read(date, cancellationToken) switch
        {
            null => new AccountSumsAnswer.UnknownBusinessDate(),
            { State: not BusinessDateState.Closed } => new AccountSumsAnswer.NotClosed(date),
            _ when valueDate > date => new AccountSumsAnswer.AfterBusinessDate(date),
            _ => await Sums(account, currency, valueDate, date, cancellationToken),
        };
    }

    /// <summary>
    /// The two sums, in one statement, so that both are of one moment. The lines are found by the index of an account and its line numbers,
    /// and the dates of each by the key of its posting.
    /// </summary>
    private async Task<AccountSumsAnswer> Sums(AccountId account, Currency currency, BusinessDate valueDate, BusinessDate? closed, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var postings = context.Postings.Where(posting => posting.ValueDate <= valueDate);
        if (closed is { } date)
        {
            postings = postings.Where(posting => posting.BookingDate <= date);
        }

        var sums = await context.PostingLines
            .Where(line => line.AccountId == account.Value)
            .Where(line => postings.Any(posting => posting.PostingId == line.PostingId))
            .GroupBy(line => new { line.Side, line.Currency })
            .Select(lines => new { lines.Key.Side, lines.Key.Currency, Sum = lines.Sum(line => EF.Property<decimal>(line, "_amount")) })
            .ToListAsync(cancellationToken);
        if (sums.Find(sum => sum.Currency != currency) is { } another)
        {
            throw new InvalidOperationException($"The account {account} has a line in {another.Currency}, and is kept in {currency}.");
        }

        Money Sum(Side side) => Money.Of(sums.Find(sum => sum.Side == side)?.Sum ?? 0m, currency);
        return new AccountSumsAnswer.Found(AccountSums.Of(debits: Sum(Side.Debit), credits: Sum(Side.Credit)));
    }
}
