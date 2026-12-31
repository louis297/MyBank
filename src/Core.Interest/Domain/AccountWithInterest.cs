using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>An account that was kept elsewhere before, with what it had earned there and had not been paid (MG3 R14 and R21).</summary>
public sealed record AccountWithInterest
{
    /// <summary>Throws for an opening accrued interest below zero: such an account is not taken on.</summary>
    public AccountWithInterest(AccountToTakeOn account, UnroundedAmount openingAccruedInterest)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(openingAccruedInterest);
        if (openingAccruedInterest < UnroundedAmount.Zero(openingAccruedInterest.Currency))
        {
            throw new ArgumentOutOfRangeException(nameof(openingAccruedInterest), "The opening accrued interest of an account that is taken on is zero or above.");
        }

        (Account, OpeningAccruedInterest) = (account, openingAccruedInterest);
    }

    /// <summary>What Core.Accounts takes on of it.</summary>
    public AccountToTakeOn Account { get; init; }

    /// <summary>What it had earned and had not been paid at the close of the day as at, as it was brought.</summary>
    public UnroundedAmount OpeningAccruedInterest { get; }
}
