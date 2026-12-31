using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>
/// The second side of every layer (MG5 R26): what the core gave of a batch, and its chart and its products, all of one moment. It came through the public interface of
/// the core projects, and nothing here is of the package.
/// </summary>
internal sealed record LoadedCore
{
    public required IReadOnlyList<CoreCustomer> Customers { get; init; }

    public required IReadOnlyList<CoreAccount> Accounts { get; init; }

    /// <summary>The trial balance as the books stand, with every GL account.</summary>
    public required TrialBalance TrialBalance { get; init; }

    /// <summary>The GL accounts of interest of each product that names them.</summary>
    public required IReadOnlyDictionary<ProductCode, InterestGlAccounts> InterestGlAccounts { get; init; }

    /// <summary>The migration transit account of each currency, from the settings that the load was given (R3).</summary>
    public required IReadOnlyDictionary<Currency, GlAccountNumber> TransitAccounts { get; init; }
}

/// <summary>A customer that the batch took on.</summary>
/// <param name="Number">Its customer number.</param>
/// <param name="Content">Its kind and its name.</param>
/// <param name="TaxData">Its tax data that holds on the business date, or null.</param>
internal sealed record CoreCustomer(CustomerNumber Number, CustomerContent Content, TaxData? TaxData);

/// <summary>An account that the batch took on, as it is now.</summary>
internal sealed record CoreAccount
{
    public required AccountNumber Number { get; init; }

    public required CustomerNumber Customer { get; init; }

    public required ProductCode? Product { get; init; }

    /// <summary>The day on which it was first opened, from its take-on record, as the next is.</summary>
    public required BusinessDate FirstOpenedOn { get; init; }

    public required BusinessDate UnusedSince { get; init; }

    public required Money Balance { get; init; }

    public required Money OnHold { get; init; }

    public required AccountState State { get; init; }

    /// <summary>Its holds in place, in the order in which they were placed.</summary>
    public required IReadOnlyList<HoldToTakeOn> Holds { get; init; }

    public required AccountFreezeToTakeOn? Freeze { get; init; }

    /// <summary>Its opening accrued interest, or null when it has none.</summary>
    public required CoreInterest? OpeningAccruedInterest { get; init; }

    public Currency Currency => Balance.Currency;
}

/// <summary>An opening accrued interest.</summary>
/// <param name="Amount">As it was brought.</param>
/// <param name="Posted">As the core rounded it: the money that stands in the GL for it.</param>
internal sealed record CoreInterest(UnroundedAmount Amount, Money Posted);
