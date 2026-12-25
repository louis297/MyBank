using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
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
/// can change the accrued interest meanwhile is an interest payment off the cycle, which takes it to zero.
/// </remarks>
public sealed class StateChanging(
    ModuleTransactions transactions, BusinessDateTaking taking, AccountReading accounts, AccountStateChanging changing, ILogger<StateChanging> logger)
{
    /// <summary>Changes the state of an account.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="asked">The account, the state that it is to go to, and why.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<StateChangeOutcome> Change(RequestId request, AccountStateChangeAsked asked, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {taking} {accounts} {changing} {logger}");
}
