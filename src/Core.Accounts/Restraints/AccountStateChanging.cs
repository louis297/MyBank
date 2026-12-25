using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What changing the state of an account gave (CL5 R17).</summary>
public abstract record ChangeAccountStateOutcome
{
    private ChangeAccountStateOutcome()
    {
    }

    /// <summary>The account left one state, and is in the other from now on.</summary>
    public sealed record Changed(AccountState From, AccountState To) : ChangeAccountStateOutcome;

    /// <summary>The request id made this change, with the same content. Nothing changed, whatever the account has become since.</summary>
    public sealed record AlreadyChanged(AccountState From, AccountState To) : ChangeAccountStateOutcome;

    /// <summary>The request id made a change with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : ChangeAccountStateOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(RestraintRefusal Reason) : ChangeAccountStateOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : ChangeAccountStateOutcome;
}

/// <summary>
/// Changing the state of an account (CL5 R17): it makes an account dormant, makes it open again, or closes it, for good. Only an account that holds nothing, has
/// nothing on hold and is not frozen is closed. It is harmless to repeat by its request id, on any later day and whatever the state of the business date.
/// </summary>
/// <remarks>
/// It works in the module transaction of its caller, and commits nothing and rolls nothing back (PE2 R13). The caller is run by
/// <see cref="ModuleTransactions.RecordOnce{T}"/>, and calls <see cref="Log"/> once that has committed.
/// </remarks>
public sealed class AccountStateChanging(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<AccountStateChanging> logger)
{
    /// <summary>Changes the state of an account, in a module transaction of its own.</summary>
    public async Task<ChangeAccountStateOutcome> Change(
        RequestId request, AccountNumber account, AccountState state, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(askedBy);
        var asked = new AccountStateChangeAsked(account, state, reason);
        var run = await transactions.RecordOnce((transaction, token) => Change(transaction, request, asked, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<ChangeAccountStateOutcome>.Done { Value: var outcome })
        {
            return new ChangeAccountStateOutcome.TryAgainLater();
        }

        Log(request, asked, askedBy, outcome);
        return outcome;
    }

    /// <summary>Logs what a change of state was answered, when that is for the log: a repeat and "try again later" are not.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="asked">What was asked for.</param>
    /// <param name="askedBy">Who asked.</param>
    /// <param name="outcome">The answer.</param>
    public void Log(RequestId request, AccountStateChangeAsked asked, AskedBy askedBy, ChangeAccountStateOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(askedBy);
        switch (outcome)
        {
            case ChangeAccountStateOutcome.Changed changed:
                logger.LogInformation(
                    "Changed the state of the account {AccountNumber} from {FromAccountState} to {AccountState}, for the request {RequestId}, which {AskedBy} sent.",
                    asked.Account.Value, changed.From.Word(), changed.To.Word(), request.Value, askedBy.Name);
                break;
            case ChangeAccountStateOutcome.Refused refused:
                logger.LogInformation("Refused to change the state of an account for the request {RequestId}: {Reason}.", request.Value, refused.Reason.Word);
                break;
            case ChangeAccountStateOutcome.RequestIdReused:
                logger.LogWarning(
                    "{AskedBy} sent the request id {RequestId} again, to change the state of an account. It made a change with other content.", askedBy.Name, request.Value);
                break;
        }
    }

    /// <summary>Changes the state of an account, in the transaction of the caller.</summary>
    /// <param name="transaction">The module transaction of the caller.</param>
    /// <param name="request">The request id.</param>
    /// <param name="asked">The account, the state that it is to go to, and why.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the operation.</param>
    public async Task<ChangeAccountStateOutcome> Change(
        ModuleTransaction transaction, RequestId request, AccountStateChangeAsked asked, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(askedBy);
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();
        var account = await LockedAccount.Take(context, asked.Account, cancellationToken);

        // Read after the lock: of two at once under one request id, the second finds the change of the first, and not the state that it left.
        if (await context.AccountStateChanges.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken) is { } before)
        {
            return account is not null && before.Content() == new AccountStateChangeContent(account.Found.Account.Id, asked.State, asked.Reason)
                ? new ChangeAccountStateOutcome.AlreadyChanged(before.FromState, before.ToState)
                : new ChangeAccountStateOutcome.RequestIdReused();
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new ChangeAccountStateOutcome.TryAgainLater();
        }

        if (asked.ReasonToRefuse(account?.Found) is { } reason)
        {
            return new ChangeAccountStateOutcome.Refused(reason);
        }

        var (its, balance) = account!.Found;
        context.AccountStateChanges.Add(new AccountStateChangeRecord
        {
            AccountId = its.Id.Value,
            FromState = balance.State,
            ToState = asked.State,
            Reason = asked.Reason.Value,
            ChangedOn = businessDate,
            ChangedBy = askedBy.Name,
            ChangedAt = time.GetUtcNow(),
            RequestId = request.Value,
        });
        await account.Becomes(balance.InState(asked.State), cancellationToken);
        return new ChangeAccountStateOutcome.Changed(balance.State, asked.State);
    }
}
