using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What lifting an account freeze gave (CL5 R15).</summary>
public abstract record LiftAccountFreezeOutcome
{
    private LiftAccountFreezeOutcome()
    {
    }

    /// <summary>The account is not frozen from now on.</summary>
    public sealed record Lifted : LiftAccountFreezeOutcome;

    /// <summary>It was lifted before. Nothing changed: the lifting that is there keeps its reason and its name.</summary>
    public sealed record AlreadyLifted : LiftAccountFreezeOutcome;

    /// <summary>No account freeze has the id.</summary>
    public sealed record UnknownAccountFreeze : LiftAccountFreezeOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : LiftAccountFreezeOutcome;
}

/// <summary>
/// The use case that lifts an account freeze (CL5 R15). Nothing of the account refuses it. It is harmless to repeat by what it asks for:
/// that this account freeze is lifted.
/// </summary>
public sealed class AccountFreezeLifting(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<AccountFreezeLifting> logger)
{
    /// <summary>Lifts an account freeze.</summary>
    public async Task<LiftAccountFreezeOutcome> Lift(AccountFreezeId freeze, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(freeze);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, freeze, reason, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<(LiftAccountFreezeOutcome Outcome, string? Account)>.Done { Value: var (outcome, account) })
        {
            return new LiftAccountFreezeOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case LiftAccountFreezeOutcome.Lifted:
                logger.LogInformation("Lifted the account freeze {AccountFreezeId} on the account {AccountNumber}, which {AskedBy} asked for.", freeze.Value, account, askedBy.Name);
                break;
            case LiftAccountFreezeOutcome.UnknownAccountFreeze:
                logger.LogInformation("Refused to lift the account freeze {AccountFreezeId}: {Reason}.", freeze.Value, "unknownAccountFreeze");
                break;
        }

        return outcome;
    }

    /// <summary>What it gives, with the number of the account of the freeze when it was lifted now.</summary>
    private async Task<(LiftAccountFreezeOutcome Outcome, string? Account)> Record(
        ModuleTransaction transaction, AccountFreezeId id, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();

        // The account freeze is read before the lock, to learn its account. It never changes.
        if (await context.AccountFreezes.AsNoTracking().SingleOrDefaultAsync(row => row.AccountFreezeId == id.Value, cancellationToken) is not { } freeze)
        {
            return (new LiftAccountFreezeOutcome.UnknownAccountFreeze(), null);
        }

        var account = await LockedAccount.Take(context, AccountId.Of(freeze.AccountId), cancellationToken);
        if (await context.AccountFreezeLifts.AnyAsync(row => row.AccountFreezeId == id.Value, cancellationToken))
        {
            return (new LiftAccountFreezeOutcome.AlreadyLifted(), null);
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return (new LiftAccountFreezeOutcome.TryAgainLater(), null);
        }

        context.AccountFreezeLifts.Add(new AccountFreezeLiftRecord
        {
            AccountFreezeId = id.Value,
            Reason = reason.Value,
            LiftedOn = businessDate,
            LiftedBy = askedBy.Name,
            LiftedAt = time.GetUtcNow(),
        });
        await account.Becomes(account.Found.Balance.WithoutFreeze(), cancellationToken);
        return (new LiftAccountFreezeOutcome.Lifted(), account.Found.Account.Number.Value);
    }
}
