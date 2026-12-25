using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.States;

/// <summary>What changing the state of an account gave (PE2 R26).</summary>
public abstract record StateChangeOutcome
{
    private StateChangeOutcome()
    {
    }

    /// <summary>What Core.Accounts answered, unchanged (CL5 R17): changed, already changed, request id reused, refused, or "try again later".</summary>
    public sealed record Answered(ChangeAccountStateOutcome Answer) : StateChangeOutcome;

    /// <summary>The account is not closed: it has accrued interest that does not round to zero. Nothing was written.</summary>
    /// <param name="Accrued">The accrued interest.</param>
    /// <param name="Rounded">What it rounds to, above zero or below it.</param>
    public sealed record AccruedInterest(UnroundedAmount Accrued, Money Rounded) : StateChangeOutcome;
}

/// <summary>
/// The use case that changes the state of an account (PE2 R26, ADR 0009 points 29 and 30): what an operator's request reaches. An account is closed only when
/// its accrued interest rounds to zero. All else is for Core.Accounts to say, by the operation of CL5 R17, which only this use case calls: a caller that went
/// past it would close an account with interest that was never paid.
/// </summary>
/// <remarks>
/// It takes no lock on the account to look at its interest. The business date lock, which it holds to its end, keeps an accrual away, and the one thing that
/// can change the accrued interest meanwhile is an operator's request, for an interest payment or for a write-off, which takes it to zero.
/// </remarks>
public sealed class StateChanging(
    ModuleTransactions transactions, BusinessDateTaking taking, AccountReading accounts, AccountStateChanging changing, ILogger<StateChanging> logger)
{
    /// <summary>Changes the state of an account.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="asked">The account, the state that it is to go to, and why.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<StateChangeOutcome> Change(RequestId request, AccountStateChangeAsked asked, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, request, asked, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<StateChangeOutcome>.Done { Value: var outcome })
        {
            return new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.TryAgainLater());
        }

        switch (outcome)
        {
            case StateChangeOutcome.Answered { Answer: var answer }:
                changing.Log(request, asked, askedBy, answer);
                break;
            case StateChangeOutcome.AccruedInterest:
                logger.LogInformation("Refused to close the account {AccountNumber} for the request {RequestId}: accruedInterest.", asked.Account.Value, request.Value);
                break;
        }

        return outcome;
    }

    private async Task<StateChangeOutcome> Record(
        ModuleTransaction transaction, RequestId request, AccountStateChangeAsked asked, AskedBy askedBy, CancellationToken cancellationToken)
    {
        // Taken before the look at the interest: from here on no close starts, and so no accrual is made.
        var took = await taking.Take(transaction, cancellationToken);
        if (asked.State == AccountState.Closed && took is TakeBusinessDateOutcome.Taken
            && await AccruedInterestOf(transaction, asked.Account, cancellationToken) is { } accrued && !AccruedMoney.AllowsClosing(accrued))
        {
            return new StateChangeOutcome.AccruedInterest(accrued, AccruedMoney.Rounded(accrued));
        }

        return new StateChangeOutcome.Answered(await changing.Change(transaction, request, asked, askedBy, cancellationToken));
    }

    /// <summary>The accrued interest of an account, or null when it has had no accrual, or none has the number.</summary>
    private async Task<UnroundedAmount?> AccruedInterestOf(ModuleTransaction transaction, AccountNumber number, CancellationToken cancellationToken)
    {
        if (await accounts.Read(transaction, number, cancellationToken) is not { Id.Value: var id })
        {
            return null;
        }

        await using var context = transaction.InterestContext();
        return (await context.AccruedInterest.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == id, cancellationToken))?.Amount;
    }
}
