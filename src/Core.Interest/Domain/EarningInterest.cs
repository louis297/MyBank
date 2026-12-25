using MyBank.Core.Accounts.Domain;
using MyBank.Core.Products.Domain;

namespace MyBank.Core.Interest.Domain;

/// <summary>Which accounts earn interest (PE2 R18, ADR 0009 point 5).</summary>
public static class EarningInterest
{
    /// <summary>
    /// Whether an account does: its product pays interest and names its GL accounts of interest, and the account is not closed. A dormant account earns, and
    /// so does one that is frozen.
    /// </summary>
    /// <param name="ofItsProduct">
    /// The GL accounts of interest of its product. None when the account has no product, when its product pays no interest, and when that was opened before
    /// there was any.
    /// </param>
    /// <param name="state">The state of the account.</param>
    public static bool Is(InterestGlAccounts? ofItsProduct, AccountState state) => ofItsProduct is not null && state != AccountState.Closed;
}
