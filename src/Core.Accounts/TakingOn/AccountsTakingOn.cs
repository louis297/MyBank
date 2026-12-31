using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.TakingOn;

/// <summary>What the taking on of one account gave (MG3 R19).</summary>
public abstract record AccountTakingOnAnswer
{
    private AccountTakingOnAnswer()
    {
    }

    /// <summary>The core has the account from now on, when the transaction of the caller commits.</summary>
    /// <param name="Id">The account id that the core gave it.</param>
    /// <param name="Product">The product that it runs under.</param>
    /// <param name="Currency">Its currency, which the product gave it.</param>
    public sealed record TakenOn(AccountId Id, ProductCode Product, Currency Currency) : AccountTakingOnAnswer;

    /// <summary>The account was taken on with the same before (R25), whatever has become of it since. Nothing changed.</summary>
    /// <param name="Id">Its account id, by which the caller compares what it keeps itself.</param>
    public sealed record AlreadyTakenOn(AccountId Id) : AccountTakingOnAnswer;

    /// <summary>It is refused. Nothing of it was written.</summary>
    public sealed record Refused(AccountTakingOnRefusal Reason) : AccountTakingOnAnswer;
}

/// <summary>What the operation that takes accounts on gave (MG3 R19).</summary>
public abstract record AccountsTakingOnOutcome
{
    private AccountsTakingOnOutcome()
    {
    }

    /// <summary>Each account has its answer, in the order in which they were given.</summary>
    public sealed record Answered(IReadOnlyList<AccountTakingOnAnswer> Answers) : AccountsTakingOnOutcome;

    /// <summary>The core is not taking business. Nothing was written.</summary>
    public sealed record NotTakingBusiness(NotTakingBusinessReason Reason) : AccountsTakingOnOutcome;
}

/// <summary>
/// The operation that takes accounts on (MG3 R19): accounts that were kept elsewhere before, each with its number and with what it brings. It works in the module
/// transaction of its caller, commits nothing, rolls nothing back and logs nothing. Only Core.Interest calls it: a caller that went past Core.Interest would take
/// an account on without its opening accrued interest.
/// </summary>
/// <remarks>
/// The answer of one account does not stop the next. The caller is run by <see cref="ModuleTransactions.RecordOnce{T}"/>, as whoever calls the posting engine is.
/// </remarks>
public sealed class AccountsTakingOn(
    BusinessDateTaking taking, PostingEngine engine, PostingReading postings, ChartReading chart, ProductReading products, IAccountNumberRule rule, TimeProvider time)
{
    /// <summary>Takes the accounts on. Throws when the day as at is not the day before the business date, which the caller looks for first (R6).</summary>
    /// <param name="transaction">The module transaction of the caller.</param>
    /// <param name="batch">The batch that brings them.</param>
    /// <param name="asAt">The day at whose close they were as they are brought.</param>
    /// <param name="migrationTransit">The migration transit accounts that the caller names, by their currencies.</param>
    /// <param name="accounts">The accounts.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the operation.</param>
    public Task<AccountsTakingOnOutcome> TakeOn(
        ModuleTransaction transaction,
        BatchNumber batch,
        BusinessDate asAt,
        IReadOnlyDictionary<Currency, GlAccountNumber> migrationTransit,
        IReadOnlyList<AccountToTakeOn> accounts,
        AskedBy askedBy,
        CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{taking}{engine}{postings}{chart}{products}{rule}{time}");
}
