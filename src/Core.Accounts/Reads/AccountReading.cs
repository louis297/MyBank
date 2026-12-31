using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account as it is now, with its balance (CL2 R11 and R13, CL7 R18, CL5 R18, PE1 R18, PE5 R14). The request id of its opening is told to nobody.</summary>
/// <param name="Id">The id by which the ledger knows it.</param>
/// <param name="Number">Its account number.</param>
/// <param name="Customer">Its customer.</param>
/// <param name="Product">The product that it runs under, or null for one that was opened before there were products.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="GlAccount">The GL account that it stands under.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="OpenedBy">The name of who opened it.</param>
/// <param name="OpenedAt">The system time at which it was opened.</param>
/// <param name="Balance">Its balance, its amount on hold, its state and the date since which it is unused, as the last use case that has committed left them.</param>
/// <param name="Freeze">Its account freeze in place, or null.</param>
/// <param name="TakenOn">Its take-on record, or null for one that the core opened (MG3 R29).</param>
public sealed record Account(
    AccountId Id,
    AccountNumber Number,
    CustomerNumber Customer,
    ProductCode? Product,
    Currency Currency,
    GlAccountNumber GlAccount,
    BusinessDate OpenedOn,
    string OpenedBy,
    DateTimeOffset OpenedAt,
    AccountBalance Balance,
    AccountFreeze? Freeze,
    AccountTakeOn? TakenOn);

/// <summary>The take-on record of an account (MG3 R15 and R29). Nothing of it changes, whatever becomes of the account.</summary>
/// <param name="Batch">The batch that brought it.</param>
/// <param name="AsAt">The day as at which it was taken on.</param>
/// <param name="FirstOpenedOn">The day on which it was first opened, where it was kept before.</param>
/// <param name="UnusedSince">The day since which it was unused there.</param>
public sealed record AccountTakeOn(BatchNumber Batch, BusinessDate AsAt, BusinessDate FirstOpenedOn, BusinessDate UnusedSince);

/// <summary>
/// The read of an account with its balance (CL2 R13, CL7 R18, CL5 R18). It takes no lock and waits for none, changes nothing, and is answered
/// whatever the state of the business date.
/// </summary>
public sealed class AccountReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>The account, or null when none has the number.</summary>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<Account?> Read(AccountNumber number, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, number, cancellationToken);
    }

    /// <summary>The same, read in the module transaction of the caller (PE2 R25).</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<Account?> Read(ModuleTransaction transaction, AccountNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.AccountsContext();
        return await Read(context, number, cancellationToken);
    }

    private static async Task<Account?> Read(AccountsDbContext context, AccountNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);

        // One statement, so that the account, its balance and its account freeze are of one moment.
        var row = await context.Accounts.AsNoTracking()
            .Where(account => account.AccountNumber == number.Value)
            .LeftJoin(context.AccountBalances.AsNoTracking(), account => account.AccountId, balance => balance.AccountId, (account, balance) => new { Account = account, Balance = balance })
            .LeftJoin(context.AccountFreezes.AsNoTracking(), its => its.Balance!.AccountFreezeId, freeze => freeze.AccountFreezeId, (its, freeze) => new { its.Account, its.Balance, Freeze = freeze })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        // Written with the account and never changed, so it is right with whatever the statement before found.
        var takenOn = await context.AccountsTakenOn.AsNoTracking().SingleOrDefaultAsync(its => its.AccountId == row.Account.AccountId, cancellationToken);
        return new Account(
            AccountId.Of(row.Account.AccountId),
            number,
            CustomerNumber.Of(row.Account.CustomerNumber),
            row.Account.Product(),
            row.Account.Currency,
            GlAccountNumber.Of(row.Account.GlAccountNumber),
            row.Account.OpenedOn,
            row.Account.OpenedBy,
            row.Account.OpenedAt,
            row.Balance?.Balance() ?? throw new InvalidOperationException($"The account {number} has no balance row."),
            row.Freeze is { } freeze
                ? new AccountFreeze(AccountFreezeId.Of(freeze.AccountFreezeId), freeze.Blocks, StatedReason.Of(freeze.Reason), freeze.PlacedOn, freeze.PlacedBy, freeze.PlacedAt)
                : null,
            takenOn is null ? null : new AccountTakeOn(BatchNumber.Of(takenOn.BatchNumber), takenOn.AsAt, takenOn.FirstOpenedOn, takenOn.UnusedSince));
    }
}
