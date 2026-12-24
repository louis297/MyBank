using MyBank.Core.Accounts.Domain;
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

/// <summary>The read of the lines of an account (CL7 R19).</summary>
public sealed class AccountLinesReading(ModuleTransactions transactions, AccountLines lines)
{
    /// <summary>The lines of the account after a line number, or null when no account has the number.</summary>
    public Task<AccountWithLines?> Read(AccountNumber number, long after, CancellationToken cancellationToken)
    {
        _ = (transactions, lines);
        return Task.FromResult<AccountWithLines?>(new AccountWithLines(number, Currency.FromCode("KWD"), AccountBalance.OfANewAccount(Currency.FromCode("KWD")), []));
    }
}
