using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>
/// MG5 R7: a package in the core's own words: every value is of the type that the core's public interface takes, and the records were held to each other. That
/// it will pass a reconciliation is not said (R8).
/// </summary>
internal sealed record Package
{
    /// <summary>The name of the package: the SHA-256 of its control file (MG9 R17).</summary>
    public required string Name { get; init; }

    public required BatchNumber Batch { get; init; }

    /// <summary><c>D</c>, the day at whose close every figure of the package was true.</summary>
    public required BusinessDate AsAt { get; init; }

    /// <summary>The business date on which the core can take the package on: the day after <see cref="AsAt"/> (ADR 0010 point 13).</summary>
    public BusinessDate LoadedOn => AsAt.AddDays(1);

    /// <summary>The SHA-256 that names the extract.</summary>
    public required string Extract { get; init; }

    /// <summary>The SHA-256 of the control report.</summary>
    public required string ControlReport { get; init; }

    public required ControlTotals Totals { get; init; }

    public required CleansingReport Cleansing { get; init; }

    /// <summary>In the order of the file, as every list of this record is.</summary>
    public required IReadOnlyList<PackageCustomer> Customers { get; init; }

    public required IReadOnlyList<AccountWithInterest> Accounts { get; init; }

    public required IReadOnlyList<PackageGlBalance> GlBalances { get; init; }

    public required IReadOnlyList<PackageProduct> Products { get; init; }
}

/// <summary>A customer of a package.</summary>
/// <param name="Customer">What the core takes on.</param>
/// <param name="TaxData">Its tax data, or null when the package brings none.</param>
internal sealed record PackageCustomer(CustomerToTakeOn Customer, TaxData? TaxData);

/// <summary>What a GL account brings by an opening posting of its own.</summary>
/// <param name="GlAccount">Its number.</param>
/// <param name="Type">The type that it has to have in the core.</param>
/// <param name="Balance">Its balance, above zero on the side that raises a GL account of the type.</param>
internal sealed record PackageGlBalance(GlAccountNumber GlAccount, GlAccountType Type, Money Balance);

/// <summary>What a product of the core has to be before the package is taken on.</summary>
/// <param name="Code">Its code.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="Rate">The rate that it has to pay, or null when the package asks none.</param>
internal sealed record PackageProduct(ProductCode Code, Currency Currency, AnnualRate? Rate);
