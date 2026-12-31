using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Loading;

/// <summary>
/// What a load asks of the core (MG5 R13): six use cases, each in a transaction of its own. They stand behind one interface, so that a test can stop a load between
/// any two of them, as a kill would (R37).
/// </summary>
internal interface ICoreOfALoad
{
    Task<BeginBatchOutcome> Begin(Package package, CancellationToken cancellationToken);

    /// <summary>Takes a page of customers on.</summary>
    Task<TakeCustomersOnOutcome> TakeOn(Package package, IReadOnlyList<CustomerToTakeOn> page, CancellationToken cancellationToken);

    /// <summary>Sets the tax data of a customer, from the business date of the load on.</summary>
    Task<SetTaxDataOutcome> Set(Package package, CustomerNumber customer, TaxData taxData, CancellationToken cancellationToken);

    /// <summary>Takes a page of accounts on, against the migration transit accounts of their currencies.</summary>
    Task<TakeAccountsOnOutcome> TakeOn(
        Package package, IReadOnlyList<MigrationTransitAccount> transitAccounts, IReadOnlyList<AccountWithInterest> page, CancellationToken cancellationToken);

    /// <summary>Makes the opening posting of a GL account.</summary>
    Task<GlOpeningPostingOutcome> Post(Package package, PackageGlBalance balance, GlAccountNumber transitAccount, CancellationToken cancellationToken);

    Task<EndBatchOutcome> End(Package package, CancellationToken cancellationToken);
}

/// <summary>The use cases of the core, asked for in the name <c>migration-load</c> (R15).</summary>
internal sealed class CoreOfALoad(
    BatchBeginning beginning, CustomersTakingOn customers, TaxDataSetting taxData, TakingOnAccounts accounts, GlOpeningPostings glPostings, BatchEnding ending) : ICoreOfALoad
{
    private static readonly AskedBy Load = AskedBy.Of("migration-load");

    public Task<BeginBatchOutcome> Begin(Package package, CancellationToken cancellationToken) =>
        beginning.Begin(package.Batch, PackageName.Of(package.Name), package.AsAt, Load, cancellationToken);

    public Task<TakeCustomersOnOutcome> TakeOn(Package package, IReadOnlyList<CustomerToTakeOn> page, CancellationToken cancellationToken) =>
        customers.TakeOn(package.Batch, page, Load, cancellationToken);

    public Task<SetTaxDataOutcome> Set(Package package, CustomerNumber customer, TaxData taxDataOfIt, CancellationToken cancellationToken) =>
        taxData.Set(TaxDataRequestId.OfATakingOn(customer), new TaxDataChange(customer, package.LoadedOn, taxDataOfIt), Load, cancellationToken);

    public Task<TakeAccountsOnOutcome> TakeOn(
        Package package, IReadOnlyList<MigrationTransitAccount> transitAccounts, IReadOnlyList<AccountWithInterest> page, CancellationToken cancellationToken) =>
        accounts.TakeOn(package.Batch, package.AsAt, transitAccounts, page, Load, cancellationToken);

    public Task<GlOpeningPostingOutcome> Post(Package package, PackageGlBalance balance, GlAccountNumber transitAccount, CancellationToken cancellationToken) =>
        glPostings.Post(package.Batch, package.AsAt, balance.GlAccount, balance.Balance, transitAccount, Load, cancellationToken);

    public Task<EndBatchOutcome> End(Package package, CancellationToken cancellationToken) => ending.End(package.Batch, PackageName.Of(package.Name), Load, cancellationToken);
}
