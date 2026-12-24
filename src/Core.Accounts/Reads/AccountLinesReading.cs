using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>Lines of an account with its balance, as they are at one moment (CL7 R19).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="Balance">Its balance and its last line number.</param>
/// <param name="Lines">
/// The lines, in the order of their line numbers. When the last of them is below the last line number of the account, there are more.
/// </param>
public sealed record AccountWithLines(AccountNumber Number, Currency Currency, AccountBalance Balance, IReadOnlyList<AccountLine> Lines);

/// <summary>
/// The read of the lines of an account with its balance (CL7 R19). It reads in one picture, so that the balance is what the lines leave. It
/// takes no lock and waits for none, changes nothing, and is answered whatever the state of the business date.
/// </summary>
public sealed class AccountLinesReading(ModuleTransactions transactions, AccountLines lines)
{
    /// <summary>How many lines are given at most.</summary>
    private const int AtMost = 100;

    /// <summary>The account with its lines after a line number, or null when none has the number.</summary>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="after">The line number to read after, 0 or above.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AccountWithLines?> Read(AccountNumber number, long after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentOutOfRangeException.ThrowIfNegative(after);
        return await transactions.Picture(
            async (transaction, token) =>
            {
                await using var context = transaction.AccountsContext();
                if (await context.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.AccountNumber == number.Value, token) is not { } account)
                {
                    return null;
                }

                var balance = await context.AccountBalances.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == account.AccountId, token)
                    ?? throw new InvalidOperationException($"The account {number} has no balance row.");
                return new AccountWithLines(
                    number, account.Content().Currency, balance.Balance(), await lines.Read(transaction, AccountId.Of(account.AccountId), after, AtMost, token));
            },
            cancellationToken);
    }
}
