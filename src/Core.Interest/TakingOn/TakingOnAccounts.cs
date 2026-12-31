using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.TakingOn;

/// <summary>What the taking on of one account gave (MG3 R24).</summary>
public abstract record TakeAccountOnAnswer
{
    private TakeAccountOnAnswer()
    {
    }

    /// <summary>The core has the account from now on, with all that it brought.</summary>
    public sealed record TakenOn(AccountNumber Number) : TakeAccountOnAnswer;

    /// <summary>The account was taken on with the same before, whatever has become of it since. Nothing changed.</summary>
    public sealed record AlreadyTakenOn : TakeAccountOnAnswer;

    /// <summary>It is refused. Nothing of it was written.</summary>
    public sealed record Refused(TakeAccountOnRefusal Reason) : TakeAccountOnAnswer;
}

/// <summary>What a taking on of accounts gave (MG3 R24).</summary>
public abstract record TakeAccountsOnOutcome
{
    private TakeAccountsOnOutcome()
    {
    }

    /// <summary>Each account has its answer, in the order in which they were given.</summary>
    public sealed record Answered(IReadOnlyList<TakeAccountOnAnswer> Answers) : TakeAccountsOnOutcome;

    /// <summary>The day as at is not the day before the business date, which is given (R6). Nothing was written.</summary>
    public sealed record NotTheDayBefore(BusinessDate BusinessDate) : TakeAccountsOnOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. Nothing was written, and the same may be asked again.</summary>
    public sealed record TryAgainLater : TakeAccountsOnOutcome;
}

/// <summary>
/// The use case that takes accounts on (MG3 R24): a page of accounts that were kept elsewhere before, each with its number, its balance, its holds, its account
/// freeze and what it had earned. It is the one that a load calls, and one module transaction. It is harmless to repeat by the account number. An account that is
/// refused does not stop the next.
/// </summary>
public sealed class TakingOnAccounts(
    ModuleTransactions transactions, BusinessDateTaking taking, ProductReading products, AccountsTakingOn accounts, PostingEngine engine, ILogger<TakingOnAccounts> logger)
{
    /// <summary>The most accounts of one page.</summary>
    public const int LongestPage = 500;

    /// <summary>The most holds that the accounts of one page bring.</summary>
    public const int MostHolds = 5_000;

    /// <summary>
    /// Takes the accounts on. Throws for a list of none, for one that is longer than a page or brings more holds than one, and for a currency with two migration
    /// transit accounts.
    /// </summary>
    /// <param name="batch">The batch that brings them.</param>
    /// <param name="asAt">The day at whose close they were as they are brought.</param>
    /// <param name="migrationTransit">The migration transit account of each currency that the page needs one for.</param>
    /// <param name="page">The accounts.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<TakeAccountsOnOutcome> TakeOn(
        BatchNumber batch,
        BusinessDate asAt,
        IReadOnlyList<MigrationTransitAccount> migrationTransit,
        IReadOnlyList<AccountWithInterest> page,
        AskedBy askedBy,
        CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions}{taking}{products}{accounts}{engine}{logger}");
}
