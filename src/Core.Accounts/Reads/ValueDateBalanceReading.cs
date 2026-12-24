using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>What the read of the balance of an account on a value date answers (CL4 R12).</summary>
public abstract record ValueDateBalanceAnswer
{
    private ValueDateBalanceAnswer()
    {
    }

    /// <summary>The balance on the value date, with the sums that make it, each in the currency of the account.</summary>
    /// <param name="Number">The account number.</param>
    /// <param name="ValueDate">The value date.</param>
    /// <param name="BusinessDate">The business date at whose close the books stood so, or none: as they stand.</param>
    /// <param name="Credits">The sum of the credit lines.</param>
    /// <param name="Debits">The sum of the debit lines.</param>
    /// <param name="Balance">The credits less the debits. It may be below zero.</param>
    public sealed record Found(AccountNumber Number, BusinessDate ValueDate, BusinessDate? BusinessDate, Money Credits, Money Debits, Money Balance) : ValueDateBalanceAnswer;

    /// <summary>No account has the account number.</summary>
    public sealed record UnknownAccount : ValueDateBalanceAnswer;

    /// <summary>The value date is before the opening date of the account, which is given.</summary>
    public sealed record BeforeOpening(BusinessDate OpenedOn) : ValueDateBalanceAnswer;

    /// <summary>The core neither has the date of the close nor has had it.</summary>
    public sealed record UnknownBusinessDate : ValueDateBalanceAnswer;

    /// <summary>The date of the close is the business date, which has not closed.</summary>
    public sealed record NotClosed(BusinessDate BusinessDate) : ValueDateBalanceAnswer;

    /// <summary>The value date is after this date: the business date, or that of the close.</summary>
    public sealed record AfterBusinessDate(BusinessDate BusinessDate) : ValueDateBalanceAnswer;
}

/// <summary>
/// The read of the balance of an account on a value date (CL4 R12). It adds up the lines each time, and reads no balance row. It takes no
/// lock and waits for none, changes nothing, and is answered whatever the state of the business date.
/// </summary>
public sealed class ValueDateBalanceReading(ModuleContexts<AccountsDbContext> contexts, AccountSumsReading sums)
{
    /// <summary>The balance as the books stand: a back-dated posting that counts from the value date or before is in it.</summary>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="valueDate">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<ValueDateBalanceAnswer> AsTheBooksStand(AccountNumber number, BusinessDate valueDate, CancellationToken cancellationToken) =>
        Read(number, valueDate, closed: null, cancellationToken);

    /// <summary>
    /// The balance as the books stood at the close of a business date: no posting that was booked later is in it, whatever its value date.
    /// It is the same whenever it is asked for.
    /// </summary>
    /// <param name="date">The business date.</param>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="valueDate">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<ValueDateBalanceAnswer> AtTheCloseOf(BusinessDate date, AccountNumber number, BusinessDate valueDate, CancellationToken cancellationToken) =>
        Read(number, valueDate, date, cancellationToken);

    /// <summary>It is no picture: the row of the account never changes, and the ledger reads the sums by one statement.</summary>
    private async Task<ValueDateBalanceAnswer> Read(AccountNumber number, BusinessDate valueDate, BusinessDate? closed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        if (await Find(number, cancellationToken) is not { } account)
        {
            return new ValueDateBalanceAnswer.UnknownAccount();
        }

        if (valueDate < account.OpenedOn)
        {
            return new ValueDateBalanceAnswer.BeforeOpening(account.OpenedOn);
        }

        var (id, currency) = (AccountId.Of(account.AccountId), account.Currency);
        var answer = closed is { } date
            ? await sums.AtTheCloseOf(date, id, currency, valueDate, cancellationToken)
            : await sums.AsTheBooksStand(id, currency, valueDate, cancellationToken);
        return answer switch
        {
            AccountSumsAnswer.Found { Sums: var its } => new ValueDateBalanceAnswer.Found(number, valueDate, closed, its.Credits, its.Debits, AccountBalance.OnAValueDate(its)),
            AccountSumsAnswer.UnknownBusinessDate => new ValueDateBalanceAnswer.UnknownBusinessDate(),
            AccountSumsAnswer.NotClosed { BusinessDate: var businessDate } => new ValueDateBalanceAnswer.NotClosed(businessDate),
            AccountSumsAnswer.AfterBusinessDate { BusinessDate: var last } => new ValueDateBalanceAnswer.AfterBusinessDate(last),
            _ => throw new InvalidOperationException($"The ledger gave {answer}."),
        };
    }

    private async Task<AccountRecord?> Find(AccountNumber number, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await context.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.AccountNumber == number.Value, cancellationToken);
    }
}
