using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account with its balance (CL2 R11 and R13, CL7 R18). The request id of its opening is told to nobody.</summary>
/// <param name="Id">The id by which the ledger knows it.</param>
/// <param name="Number">Its account number.</param>
/// <param name="Content">Its customer, its currency and the GL account that it stands under.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="OpenedBy">The name of who opened it.</param>
/// <param name="OpenedAt">The system time at which it was opened.</param>
/// <param name="Balance">Its balance, as the last posting that has committed left it.</param>
public sealed record Account(
    AccountId Id, AccountNumber Number, AccountContent Content, BusinessDate OpenedOn, string OpenedBy, DateTimeOffset OpenedAt, AccountBalance Balance);

/// <summary>
/// The read of an account with its balance (CL2 R13, CL7 R18). It takes no lock and waits for none, changes nothing, and is answered
/// whatever the state of the business date.
/// </summary>
public sealed class AccountReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>The account, or null when none has the number.</summary>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<Account?> Read(AccountNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        await using var context = contexts.Create();

        // One statement, so that the account and its balance are of one moment.
        var row = await context.Accounts.AsNoTracking()
            .Where(account => account.AccountNumber == number.Value)
            .LeftJoin(context.AccountBalances.AsNoTracking(), account => account.AccountId, balance => balance.AccountId, (account, balance) => new { Account = account, Balance = balance })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new Account(
                AccountId.Of(row.Account.AccountId),
                number,
                row.Account.Content(),
                row.Account.OpenedOn,
                row.Account.OpenedBy,
                row.Account.OpenedAt,
                row.Balance?.Balance() ?? throw new InvalidOperationException($"The account {number} has no balance row."));
    }
}
