using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Migration.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Migration.Reconciling;

/// <summary>What the core gave for a reconciliation, or why it is not reconciled (MG5 R25).</summary>
internal abstract record CoreAnswer
{
    private CoreAnswer()
    {
    }

    /// <summary>The core holds the batch, whole, on the business date of its load.</summary>
    public sealed record Found(LoadedCore Core, IReadOnlyList<OwnComparison> Own) : CoreAnswer;

    /// <summary>It does not. The text is for a person.</summary>
    public sealed record Refused(string Why) : CoreAnswer;
}

/// <summary>
/// The second side of a reconciliation (MG5 R25, R26 and R33): everything that the layers and the core's own comparisons need, in one picture, by the public reads of the
/// core projects and by no table. It writes nothing.
/// </summary>
internal sealed class CoreReading(
    ModuleTransactions transactions,
    BatchReading batches,
    BusinessDateReading dates,
    CustomersOfABatchReading customers,
    HeldTaxDataReading taxData,
    AccountsOfABatchReading accounts,
    OpeningInterestReading interest,
    TrialBalanceReading trialBalances,
    ProductReading products,
    SubledgerComparing subledger,
    InterestComparing ownInterest)
{
    /// <summary>Reads the core that a package was loaded into.</summary>
    public Task<CoreAnswer> Read(Package package, IReadOnlyDictionary<Currency, GlAccountNumber> transitAccounts, CancellationToken cancellationToken) =>
        transactions.Picture((picture, token) => Read(picture, package, transitAccounts, token), cancellationToken);

    private async Task<CoreAnswer> Read(ModuleTransaction picture, Package package, IReadOnlyDictionary<Currency, GlAccountNumber> transitAccounts, CancellationToken cancellationToken)
    {
        if (WhyNot(package, await batches.Read(picture, package.Batch, cancellationToken)) is { } why)
        {
            return new CoreAnswer.Refused(why);
        }

        if (await dates.Read(picture, package.LoadedOn, cancellationToken) is not { State: not BusinessDateState.Closed })
        {
            return new CoreAnswer.Refused(
                $"business-date: the core has closed {package.LoadedOn}, the business date of the load, and no longer holds its books as at {package.AsAt}. A reconciliation is made before that close.");
        }

        var core = new LoadedCore
        {
            Customers = await Customers(picture, package, cancellationToken),
            Accounts = await Accounts(picture, package.Batch, cancellationToken),
            TrialBalance = await trialBalances.AsTheBooksStand(picture, cancellationToken),
            InterestGlAccounts = (await products.Read(picture, cancellationToken))
                .Where(product => product.InterestGlAccounts is not null)
                .ToDictionary(product => product.Code, product => product.InterestGlAccounts!),
            TransitAccounts = transitAccounts,
        };
        var (ofTheSubledger, ofTheInterest) = (await subledger.Compare(picture, cancellationToken), await ownInterest.Compare(picture, cancellationToken));
        return new CoreAnswer.Found(
            core,
            [
                new OwnComparison("subledger", ofTheSubledger.Agrees, ofTheSubledger.DifferingAccounts),
                new OwnComparison("interest", ofTheInterest.Agrees, ofTheInterest.DifferingAccounts),
            ]);
    }

    private static string? WhyNot(Package package, Batch? batch) => batch switch
    {
        null => $"batch {package.Batch.Value}: it was never begun in this core. Load the package first.",
        _ when batch.Package.Value != package.Name => $"batch {package.Batch.Value}: it was begun with another package.",
        { Ended: null } => $"batch {package.Batch.Value}: it was begun and has not ended. Load the package again, to its end.",
        _ => null,
    };

    private async Task<IReadOnlyList<CoreCustomer>> Customers(ModuleTransaction picture, Package package, CancellationToken cancellationToken)
    {
        var found = new List<CoreCustomer>();
        IReadOnlyList<CustomerOfABatch> page;
        do
        {
            page = await customers.Read(picture, package.Batch, found.Count == 0 ? null : found[^1].Number, CustomersOfABatchReading.LargestPage, cancellationToken);
            if (page.Count > 0)
            {
                var held = await taxData.Read(picture, [.. page.Select(customer => customer.Number)], package.LoadedOn, cancellationToken);
                found.AddRange(page.Select(customer => new CoreCustomer(customer.Number, new CustomerContent(customer.Kind, customer.Name), held.GetValueOrDefault(customer.Number)?.TaxData)));
            }
        }
        while (page.Count == CustomersOfABatchReading.LargestPage);

        return found;
    }

    private async Task<IReadOnlyList<CoreAccount>> Accounts(ModuleTransaction picture, BatchNumber batch, CancellationToken cancellationToken)
    {
        var found = new List<CoreAccount>();
        AccountId? after = null;
        IReadOnlyList<AccountOfABatch> page;
        do
        {
            page = await accounts.Read(picture, batch, after, AccountsOfABatchReading.LargestPage, cancellationToken);
            if (page.Count > 0)
            {
                after = page[^1].Id;
                var brought = await interest.Read(picture, [.. page.Select(account => account.Id)], cancellationToken);
                found.AddRange(page.Select(account => Of(account, brought.GetValueOrDefault(account.Id))));
            }
        }
        while (page.Count == AccountsOfABatchReading.LargestPage);

        return found;
    }

    private static CoreAccount Of(AccountOfABatch account, OpeningInterestOfAnAccount? brought) => new()
    {
        Number = account.Number,
        Customer = account.Customer,
        Product = account.Product,
        FirstOpenedOn = account.TakenOn.FirstOpenedOn,
        UnusedSince = account.TakenOn.UnusedSince,
        Balance = account.Balance.Kept,
        OnHold = account.Balance.OnHold,
        State = account.Balance.State,
        Holds = [.. account.Holds.Select(hold => new HoldToTakeOn(hold.Money, hold.Reason))],
        Freeze = account.Freeze is { } freeze ? new AccountFreezeToTakeOn(freeze.Blocks, freeze.Reason) : null,
        OpeningAccruedInterest = brought is null ? null : new CoreInterest(brought.Amount, brought.Money),
    };
}
