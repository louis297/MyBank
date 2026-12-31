using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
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
    public async Task<TakeCustomersOnOutcome> TakeOn(BatchNumber batch, IReadOnlyList<CustomerToTakeOn> customers, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(customers);
        ArgumentNullException.ThrowIfNull(askedBy);
        if (customers.Count is < 1 or > LongestPage)
        {
            throw new ArgumentException($"A page has 1 to {LongestPage} customers, and this one has {customers.Count}.", nameof(customers));
        }

        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, batch, customers, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<TakeCustomersOnOutcome>.Done { Value: TakeCustomersOnOutcome.Answered { Answers: var answers } outcome })
        {
            return new TakeCustomersOnOutcome.TryAgainLater();
        }

        logger.LogInformation(
            "Took customers on for the batch {BatchNumber}, which {AskedBy} asked for: {TakenOn} taken on, {AlreadyTakenOn} taken on already, {Refused} refused.",
            batch.Value,
            askedBy.Name,
            answers.Count(answer => answer is CustomerTakingOnAnswer.TakenOn),
            answers.Count(answer => answer is CustomerTakingOnAnswer.AlreadyTakenOn),
            answers.Count(answer => answer is CustomerTakingOnAnswer.Refused));
        foreach (var (customer, answer) in customers.Zip(answers))
        {
            if (answer is CustomerTakingOnAnswer.Refused { Reason: var reason })
            {
                // Two customers under one number is a fault of the batch or of the core, and not of the bank's business, so it is a warning.
                logger.Log(
                    reason is CustomerTakingOnRefusal.CustomerNumberUsed ? LogLevel.Warning : LogLevel.Information,
                    "Refused to take on the customer {CustomerNumber}: {Reason}.",
                    customer.Number.Value,
                    reason.Word);
            }
        }

        return outcome;
    }

    private async Task<TakeCustomersOnOutcome> Record(
        ModuleTransaction transaction, BatchNumber batch, IReadOnlyList<CustomerToTakeOn> customers, AskedBy askedBy, CancellationToken cancellationToken)
    {
        if (await taking.Take(transaction, cancellationToken) is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new TakeCustomersOnOutcome.TryAgainLater();
        }

        await using var context = transaction.AccountsContext();
        var numbers = customers.Select(customer => customer.Number.Value).ToList();
        var there = (await context.Customers.AsNoTracking().Where(row => numbers.Contains(row.CustomerNumber)).ToListAsync(cancellationToken))
            .ToDictionary(row => CustomerNumber.Of(row.CustomerNumber), row => row.Content());
        var at = time.GetUtcNow();
        var answers = new List<CustomerTakingOnAnswer>(customers.Count);
        var takenOn = new List<CustomerTakenOnRecord>();
        foreach (var customer in customers)
        {
            answers.Add(Answer(customer, there));
            if (answers[^1] is not CustomerTakingOnAnswer.TakenOn)
            {
                continue;
            }

            there.Add(customer.Number, customer.Content);
            context.Customers.Add(new CustomerRecord
            {
                CustomerNumber = customer.Number.Value,
                CustomerKind = customer.Content.Kind,
                Name = customer.Content.Name.Value,
                OpenedOn = businessDate,
                OpenedBy = askedBy.Name,
                OpenedAt = at,
                RequestId = TakingOnRequestIds.OfACustomer(customer.Number).Value,
            });
            takenOn.Add(new CustomerTakenOnRecord { CustomerNumber = customer.Number.Value, BatchNumber = batch.Value });
        }

        // The customers first: the model does not know the foreign key of their take-on records.
        await context.SaveChangesAsync(cancellationToken);
        context.CustomersTakenOn.AddRange(takenOn);
        await context.SaveChangesAsync(cancellationToken);
        return new TakeCustomersOnOutcome.Answered(answers);
    }

    /// <summary>The first answer that holds. A customer that was given before it in the page is there already.</summary>
    private static CustomerTakingOnAnswer Answer(CustomerToTakeOn customer, Dictionary<CustomerNumber, CustomerContent> there)
    {
        if (customer.Number.IsInTheRangeOfTheCore)
        {
            return new CustomerTakingOnAnswer.Refused(new CustomerTakingOnRefusal.CustomerNumberOfTheCore());
        }

        if (!there.TryGetValue(customer.Number, out var content))
        {
            return new CustomerTakingOnAnswer.TakenOn();
        }

        return content == customer.Content ? new CustomerTakingOnAnswer.AlreadyTakenOn() : new CustomerTakingOnAnswer.Refused(new CustomerTakingOnRefusal.CustomerNumberUsed());
    }
}
