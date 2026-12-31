using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.TakingOn;

/// <summary>What the taking on of one customer gave (MG3 R13).</summary>
public abstract record CustomerTakingOnAnswer
{
    private CustomerTakingOnAnswer()
    {
    }

    /// <summary>The core has the customer from now on, under the number that it had.</summary>
    public sealed record TakenOn : CustomerTakingOnAnswer;

    /// <summary>The core has the customer already, whichever batch brought it. Nothing changed.</summary>
    public sealed record AlreadyTakenOn : CustomerTakingOnAnswer;

    /// <summary>It is refused. Nothing of it was written.</summary>
    public sealed record Refused(CustomerTakingOnRefusal Reason) : CustomerTakingOnAnswer;
}

/// <summary>What a taking on of customers gave (MG3 R13).</summary>
public abstract record TakeCustomersOnOutcome
{
    private TakeCustomersOnOutcome()
    {
    }

    /// <summary>Each customer has its answer, in the order in which they were given.</summary>
    public sealed record Answered(IReadOnlyList<CustomerTakingOnAnswer> Answers) : TakeCustomersOnOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. Nothing was written, and the same may be asked again.</summary>
    public sealed record TryAgainLater : TakeCustomersOnOutcome;
}

/// <summary>
/// The use case that takes customers on (MG3 R13): a page of customers that were kept elsewhere before, each with the customer number that it had. It is harmless
/// to repeat by the customer number. A customer that is refused does not stop the next. No number is issued.
/// </summary>
public sealed class CustomersTakingOn(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<CustomersTakingOn> logger)
{
    /// <summary>The most customers of one page.</summary>
    public const int LongestPage = 500;

    /// <summary>Takes the customers on. Throws for a list of none, and for one that is longer than a page.</summary>
    /// <param name="batch">The batch that brings them.</param>
    /// <param name="customers">The customers.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<TakeCustomersOnOutcome> TakeOn(BatchNumber batch, IReadOnlyList<CustomerToTakeOn> customers, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions}{taking}{time}{logger}");
}
