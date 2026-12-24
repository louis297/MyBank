using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What placing an account freeze gave (CL5 R14).</summary>
public abstract record PlaceAccountFreezeOutcome
{
    private PlaceAccountFreezeOutcome()
    {
    }

    /// <summary>The account is frozen from now on.</summary>
    public sealed record Placed(AccountFreezeId Id) : PlaceAccountFreezeOutcome;

    /// <summary>The request id placed this account freeze, with the same content. Nothing changed, whatever has become of the freeze since.</summary>
    public sealed record AlreadyPlaced(AccountFreezeId Id) : PlaceAccountFreezeOutcome;

    /// <summary>The request id placed an account freeze with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : PlaceAccountFreezeOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(RestraintRefusal Reason) : PlaceAccountFreezeOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : PlaceAccountFreezeOutcome;
}

/// <summary>
/// The use case that freezes an account (CL5 R14): it blocks debits, or all activity, for as long as the account freeze is in place. It
/// moves no money and changes no hold. It is harmless to repeat by its request id, on any later day and whatever the state of the business date.
/// </summary>
public sealed class AccountFreezePlacing(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<AccountFreezePlacing> logger)
{
    /// <summary>Places an account freeze.</summary>
    public async Task<PlaceAccountFreezeOutcome> Place(
        RequestId request, AccountNumber account, FreezeBlocks blocks, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(askedBy);
        var asked = new AccountFreezeAsked(account, blocks, reason);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, request, asked, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<PlaceAccountFreezeOutcome>.Done { Value: var outcome })
        {
            return new PlaceAccountFreezeOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case PlaceAccountFreezeOutcome.Placed placed:
                logger.LogInformation(
                    "Placed the account freeze {AccountFreezeId} on the account {AccountNumber}, which blocks {Blocks}, for the request {RequestId}, which {AskedBy} sent.",
                    placed.Id.Value, account.Value, blocks.Word(), request.Value, askedBy.Name);
                break;
            case PlaceAccountFreezeOutcome.Refused refused:
                logger.LogInformation("Refused to place an account freeze for the request {RequestId}: {Reason}.", request.Value, refused.Reason.Word);
                break;
            case PlaceAccountFreezeOutcome.RequestIdReused:
                logger.LogWarning(
                    "{AskedBy} sent the request id {RequestId} again, to place an account freeze. It placed one with other content.", askedBy.Name, request.Value);
                break;
        }

        return outcome;
    }

    private async Task<PlaceAccountFreezeOutcome> Record(
        ModuleTransaction transaction, RequestId request, AccountFreezeAsked asked, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();
        var account = await LockedAccount.Take(context, asked.Account, cancellationToken);

        // Read after the lock: of two at once under one request id, the second finds the freeze of the first, and not a frozen account.
        if (await context.AccountFreezes.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken) is { } before)
        {
            return account is not null && before.Content() == new AccountFreezeContent(account.Found.Account.Id, asked.Blocks, asked.Reason)
                ? new PlaceAccountFreezeOutcome.AlreadyPlaced(AccountFreezeId.Of(before.AccountFreezeId))
                : new PlaceAccountFreezeOutcome.RequestIdReused();
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new PlaceAccountFreezeOutcome.TryAgainLater();
        }

        if (asked.ReasonToRefuse(account?.Found) is { } reason)
        {
            return new PlaceAccountFreezeOutcome.Refused(reason);
        }

        var (its, balance) = account!.Found;
        var freeze = new AccountFreezeRecord
        {
            AccountId = its.Id.Value,
            Blocks = asked.Blocks,
            Reason = asked.Reason.Value,
            PlacedOn = businessDate,
            PlacedBy = askedBy.Name,
            PlacedAt = time.GetUtcNow(),
            RequestId = request.Value,
        };
        context.AccountFreezes.Add(freeze);

        // The database gives the id, which the balance row then names.
        await context.SaveChangesAsync(cancellationToken);
        var id = AccountFreezeId.Of(freeze.AccountFreezeId);
        await account.Becomes(balance.WithFreeze(new AccountFreezeInPlace(id, asked.Blocks)), cancellationToken);
        return new PlaceAccountFreezeOutcome.Placed(id);
    }
}
