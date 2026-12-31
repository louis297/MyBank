using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>Why an account is not taken on (MG3 R19), as far as it is for Core.Accounts to say. Nothing of it is written.</summary>
public abstract record AccountTakingOnRefusal
{
    private AccountTakingOnRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry.</summary>
    public string Word { get; }

    /// <summary>The account number is one of the account number rule's own serials (R11).</summary>
    public sealed record AccountNumberOfTheCore() : AccountTakingOnRefusal("accountNumberOfTheCore");

    /// <summary>An account has the number, and the core opened it or took it on with something else (R25).</summary>
    public sealed record AccountNumberUsed() : AccountTakingOnRefusal("accountNumberUsed");

    /// <summary>No customer has the customer number.</summary>
    public sealed record UnknownCustomer() : AccountTakingOnRefusal("unknownCustomer");

    /// <summary>No product has the product code.</summary>
    public sealed record UnknownProduct() : AccountTakingOnRefusal("unknownProduct");

    /// <summary>What the account brings is in another currency than its product, whose currency is given.</summary>
    public sealed record WrongCurrency(Currency Currency) : AccountTakingOnRefusal("wrongCurrency");

    /// <summary>The day on which it was first opened, or the day since which it was unused, is after the day as at.</summary>
    public sealed record DayAfterTheDayAsAt() : AccountTakingOnRefusal("dayAfterTheDayAsAt");

    /// <summary>Its holds add up to more than its balance (R17). Their sum is given.</summary>
    public sealed record HoldsAboveBalance(Money OnHold) : AccountTakingOnRefusal("holdsAboveBalance");

    /// <summary>
    /// It brings a balance, and the caller named no migration transit account for the currency, or one that the chart does not have, that is in another currency or
    /// that accounts stand under (R7).
    /// </summary>
    public sealed record NoMigrationTransitAccount(Currency Currency) : AccountTakingOnRefusal("noMigrationTransitAccount");
}
