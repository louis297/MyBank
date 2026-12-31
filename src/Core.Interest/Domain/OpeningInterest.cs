using MyBank.Core.Accounts.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>The rule of the opening accrued interest (MG3 R21): which account that is taken on gets a record of it.</summary>
public static class OpeningInterest
{
    /// <summary>
    /// The reason to refuse an account for its opening accrued interest, or null when there is none. The core does not drop a figure that it was given: interest
    /// under a product that pays none has no place.
    /// </summary>
    /// <param name="currency">The currency of its product.</param>
    /// <param name="glAccounts">The GL accounts of interest of its product, or null when it names none.</param>
    /// <param name="brought">What the account brings.</param>
    public static TakeAccountOnRefusal? ReasonToRefuse(Currency currency, InterestGlAccounts? glAccounts, UnroundedAmount brought)
    {
        ArgumentNullException.ThrowIfNull(brought);
        if (brought.Currency != currency)
        {
            return new TakeAccountOnRefusal.OfTheAccount(new AccountTakingOnRefusal.WrongCurrency(currency));
        }

        return glAccounts is null && brought > UnroundedAmount.Zero(currency) ? new TakeAccountOnRefusal.InterestUnderAProductThatPaysNone() : null;
    }
}
