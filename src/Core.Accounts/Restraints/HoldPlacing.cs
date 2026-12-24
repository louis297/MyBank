using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What placing a hold gave (CL5 R11).</summary>
public abstract record PlaceHoldOutcome
{
    private PlaceHoldOutcome()
    {
    }

    /// <summary>The money is set aside from now on.</summary>
    public sealed record Placed(HoldId Id) : PlaceHoldOutcome;

    /// <summary>The request id placed this hold, with the same content. Nothing changed, whatever has become of the hold since.</summary>
    public sealed record AlreadyPlaced(HoldId Id) : PlaceHoldOutcome;

    /// <summary>The request id placed a hold with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : PlaceHoldOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(RestraintRefusal Reason) : PlaceHoldOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : PlaceHoldOutcome;
}

/// <summary>
/// The use case that sets money of an account aside by a hold (CL5 R11). Nothing is posted: the hold lowers what the account has available,
/// for as long as it is in place, and the ledger is told nothing. It is harmless to repeat by its request id, on any later day and whatever
/// the state of the business date.
/// </summary>
public sealed class HoldPlacing(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<HoldPlacing> logger)
{
    /// <summary>Places a hold. Throws when the money is not above zero.</summary>
    public async Task<PlaceHoldOutcome> Place(
        RequestId request, AccountNumber account, Money money, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(askedBy);
        var asked = new HoldAsked(account, money, reason);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, request, asked, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<PlaceHoldOutcome>.Done { Value: var outcome })
        {
            return new PlaceHoldOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case PlaceHoldOutcome.Placed placed:
                logger.LogInformation(
                    "Placed the hold {HoldId} on the account {AccountNumber}, for the request {RequestId}, which {AskedBy} sent.",
                    placed.Id.Value, account.Value, request.Value, askedBy.Name);
                break;
            case PlaceHoldOutcome.Refused refused:
                logger.LogInformation("Refused to place a hold for the request {RequestId}: {Reason}.", request.Value, refused.Reason.Word);
                break;
            case PlaceHoldOutcome.RequestIdReused:
                logger.LogWarning("{AskedBy} sent the request id {RequestId} again, to place a hold. It placed one with other content.", askedBy.Name, request.Value);
                break;
        }

        return outcome;
    }

    private async Task<PlaceHoldOutcome> Record(ModuleTransaction transaction, RequestId request, HoldAsked asked, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();
        var account = await LockedAccount.Take(context, asked.Account, cancellationToken);

        // Read after the lock: of two at once under one request id, the second finds the hold of the first, and not too little money.
        if (await context.Holds.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken) is { } before)
        {
            return account is not null && before.Content() == new HoldContent(account.Found.Account.Id, asked.Money, asked.Reason)
                ? new PlaceHoldOutcome.AlreadyPlaced(HoldId.Of(before.HoldId))
                : new PlaceHoldOutcome.RequestIdReused();
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new PlaceHoldOutcome.TryAgainLater();
        }

        if (asked.ReasonToRefuse(account?.Found) is { } reason)
        {
            return new PlaceHoldOutcome.Refused(reason);
        }

        var (its, balance) = account!.Found;
        var hold = new HoldRecord
        {
            AccountId = its.Id.Value,
            Currency = its.Currency,
            Amount = asked.Money,
            Reason = asked.Reason.Value,
            PlacedOn = businessDate,
            PlacedBy = askedBy.Name,
            PlacedAt = time.GetUtcNow(),
            RequestId = request.Value,
        };
        context.Holds.Add(hold);
        await account.Becomes(balance.WithHold(asked.Money), cancellationToken);
        return new PlaceHoldOutcome.Placed(HoldId.Of(hold.HoldId));
    }
}
