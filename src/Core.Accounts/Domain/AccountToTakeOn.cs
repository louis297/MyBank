using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// An account that was kept elsewhere before, as a load brings it (MG3 R14), but for its opening accrued interest, which is Core.Interest's. It has no currency and
/// no GL account of its own: the product gives both.
/// </summary>
public sealed record AccountToTakeOn
{
    private readonly Money _balance = null!;

    /// <summary>The account number that it had, and keeps, as the account number rule has read it.</summary>
    public required AccountNumber Number { get; init; }

    /// <summary>The customer number of its customer.</summary>
    public required CustomerNumber Customer { get; init; }

    /// <summary>The product that it is to run under.</summary>
    public required ProductCode Product { get; init; }

    /// <summary>The day on which it was first opened, where it was kept before.</summary>
    public required BusinessDate FirstOpenedOn { get; init; }

    /// <summary>The day since which it was unused there.</summary>
    public required BusinessDate UnusedSince { get; init; }

    /// <summary>What it held at the close of the day as at. Throws for a balance below zero: such an account is not taken on.</summary>
    public required Money Balance
    {
        get => _balance;
        init => _balance = value is not null && value < Money.Zero(value.Currency)
            ? throw new ArgumentOutOfRangeException(nameof(value), "The balance of an account that is taken on is zero or above.")
            : value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Its holds that were in place, in the order in which they are to be placed.</summary>
    public IReadOnlyList<HoldToTakeOn> Holds { get; init; } = [];

    /// <summary>Its account freeze that was in place, or null.</summary>
    public AccountFreezeToTakeOn? Freeze { get; init; }

    /// <summary>The sum of the money of its holds. Throws when one is in another currency than the balance, which is a reason to refuse the account.</summary>
    public Money OnHold => Holds.Aggregate(Money.Zero(Balance.Currency), (sum, hold) => sum + hold.Money);

    /// <summary>The first reason to refuse it that what it brings gives, or null when there is none.</summary>
    /// <param name="currency">The currency of its product.</param>
    /// <param name="asAt">The day as at.</param>
    public AccountTakingOnRefusal? ReasonToRefuse(Currency currency, BusinessDate asAt)
    {
        if (Balance.Currency != currency || Holds.Any(hold => hold.Money.Currency != currency))
        {
            return new AccountTakingOnRefusal.WrongCurrency(currency);
        }

        if (FirstOpenedOn > asAt || UnusedSince > asAt)
        {
            return new AccountTakingOnRefusal.DayAfterTheDayAsAt();
        }

        // One by one they are held to nothing: they were in place at the close of the day as at.
        return OnHold > Balance ? new AccountTakingOnRefusal.HoldsAboveBalance(OnHold) : null;
    }
}
