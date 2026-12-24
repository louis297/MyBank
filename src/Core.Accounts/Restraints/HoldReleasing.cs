using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What releasing a hold gave (CL5 R12).</summary>
public abstract record ReleaseHoldOutcome
{
    private ReleaseHoldOutcome()
    {
    }

    /// <summary>The money is no longer set aside.</summary>
    public sealed record Released : ReleaseHoldOutcome;

    /// <summary>The hold was released before. Nothing changed: the release that is there keeps its reason and its name.</summary>
    public sealed record AlreadyReleased : ReleaseHoldOutcome;

    /// <summary>No hold has the id.</summary>
    public sealed record UnknownHold : ReleaseHoldOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : ReleaseHoldOutcome;
}

/// <summary>
/// The use case that releases a hold (CL5 R12), in whole. Nothing of the account refuses it, as it takes nothing from the account. It is
/// harmless to repeat by what it asks for: that this hold is released.
/// </summary>
public sealed class HoldReleasing(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<HoldReleasing> logger)
{
    /// <summary>Releases a hold.</summary>
    public async Task<ReleaseHoldOutcome> Release(HoldId hold, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, hold, reason, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<(ReleaseHoldOutcome Outcome, string? Account)>.Done { Value: var (outcome, account) })
        {
            return new ReleaseHoldOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case ReleaseHoldOutcome.Released:
                logger.LogInformation("Released the hold {HoldId} on the account {AccountNumber}, which {AskedBy} asked for.", hold.Value, account, askedBy.Name);
                break;
            case ReleaseHoldOutcome.UnknownHold:
                logger.LogInformation("Refused to release the hold {HoldId}: {Reason}.", hold.Value, "unknownHold");
                break;
        }

        return outcome;
    }

    /// <summary>What it gives, with the number of the account of the hold when it was released now.</summary>
    private async Task<(ReleaseHoldOutcome Outcome, string? Account)> Record(
        ModuleTransaction transaction, HoldId id, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();

        // The hold is read before the lock, to learn its account. It never changes.
        if (await context.Holds.AsNoTracking().SingleOrDefaultAsync(row => row.HoldId == id.Value, cancellationToken) is not { } hold)
        {
            return (new ReleaseHoldOutcome.UnknownHold(), null);
        }

        var account = await LockedAccount.Take(context, AccountId.Of(hold.AccountId), cancellationToken);
        if (await context.HoldReleases.AnyAsync(row => row.HoldId == id.Value, cancellationToken))
        {
            return (new ReleaseHoldOutcome.AlreadyReleased(), null);
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return (new ReleaseHoldOutcome.TryAgainLater(), null);
        }

        context.HoldReleases.Add(new HoldReleaseRecord
        {
            HoldId = id.Value,
            Reason = reason.Value,
            ReleasedOn = businessDate,
            ReleasedBy = askedBy.Name,
            ReleasedAt = time.GetUtcNow(),
        });
        await account.Becomes(account.Found.Balance.WithoutHold(hold.Amount), cancellationToken);
        return (new ReleaseHoldOutcome.Released(), account.Found.Account.Number.Value);
    }
}
