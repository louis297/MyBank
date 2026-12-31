using System.Globalization;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Loading;

/// <summary>How much a load asks of the core at once (MG5 R15).</summary>
/// <param name="Customers">The most customers of a page.</param>
/// <param name="Accounts">The most accounts of a page.</param>
/// <param name="Holds">The most holds that the accounts of a page bring.</param>
internal sealed record PageSizes(int Customers, int Accounts, int Holds)
{
    /// <summary>As much as the core takes at once.</summary>
    public static PageSizes Usual { get; } = new(CustomersTakingOn.LongestPage, TakingOnAccounts.LongestPage, TakingOnAccounts.MostHolds);
}

/// <summary>How a load asks the core. A test puts something around the core, so that it can stop a load between two of its calls (MG5 R37).</summary>
/// <param name="Sizes">How much a page holds.</param>
/// <param name="Around">Gives the core that the load is to ask.</param>
internal sealed record LoadSetup(PageSizes Sizes, Func<ICoreOfALoad, ICoreOfALoad> Around)
{
    /// <summary>The core itself, with pages as large as it takes.</summary>
    public static LoadSetup Usual { get; } = new(PageSizes.Usual, core => core);
}

/// <summary>
/// MG5 R13 and R15 to R21: the load of a package into a core that has what it needs: it begins the batch, has the core take on the customers with their tax data,
/// then the accounts, then the balances of the GL accounts, ends the batch, and says what each migration transit account holds. It asks for every page from the
/// first, also when it goes on: what the core has already is answered so. It keeps no place of its own, and takes nothing back.
/// </summary>
internal sealed class Load(ICoreOfALoad core, GlAccountBalances balances, IReadOnlyDictionary<Currency, GlAccountNumber> transitAccounts, PageSizes sizes, TextWriter output, TextWriter error)
{
    /// <summary>Loads the package, and gives the exit code.</summary>
    public Task<int> Run(Package package, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{core} {balances} {transitAccounts} {sizes} {output} {error}");
}
