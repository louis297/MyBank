using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Store;

/// <summary>
/// One account, held with the lock on it to the end of the transaction (CL5 R6): what holds, freezes or closes an account decides by it, and
/// writes what the account is afterwards. The business date lock is taken before it.
/// </summary>
internal sealed class LockedAccount
{
    private readonly LockedBalances _balances;

    private LockedAccount(FoundAccount found, LockedBalances balances) => (Found, _balances) = (found, balances);

    /// <summary>The account, as it is under its lock.</summary>
    public FoundAccount Found { get; }

    /// <summary>Takes the lock on the account that has the number. Null when none has it: then there is nothing to lock.</summary>
    public static async Task<LockedAccount?> Take(AccountsDbContext context, AccountNumber number, CancellationToken cancellationToken) =>
        await context.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.AccountNumber == number.Value, cancellationToken) is { } row
            ? await Take(context, row, cancellationToken)
            : null;

    /// <summary>Takes the lock on the account of a record that was read, which is there.</summary>
    public static async Task<LockedAccount> Take(AccountsDbContext context, AccountId account, CancellationToken cancellationToken) =>
        await Take(context, await context.Accounts.AsNoTracking().SingleAsync(row => row.AccountId == account.Value, cancellationToken), cancellationToken);

    private static async Task<LockedAccount> Take(AccountsDbContext context, AccountRecord row, CancellationToken cancellationToken)
    {
        var account = row.ToAPosting();
        var balances = await LockedBalances.Take(context, [account.Id], cancellationToken);
        return new LockedAccount(new FoundAccount(account, balances.Of(account.Id)), balances);
    }

    /// <summary>Writes what the account is from now on, with whatever else the context was given to write.</summary>
    public Task Becomes(AccountBalance balance, CancellationToken cancellationToken) => _balances.Becomes(Found.Account.Id, balance, cancellationToken);
}
