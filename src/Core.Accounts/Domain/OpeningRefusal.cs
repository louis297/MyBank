using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// Why an opening is refused (CL2 R7 and R12): a reason of the bank's business. A refusal writes nothing, so it uses up no request id and
/// no serial.
/// </summary>
public abstract record OpeningRefusal
{
    private OpeningRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry and on the wire.</summary>
    public string Word { get; }

    /// <summary>The last customer number has been issued.</summary>
    public sealed record NoCustomerNumberLeft() : OpeningRefusal("noCustomerNumberLeft");

    /// <summary>No customer has the customer number.</summary>
    public sealed record UnknownCustomer() : OpeningRefusal("unknownCustomer");

    /// <summary>The chart has no GL account with the number.</summary>
    public sealed record UnknownGlAccount() : OpeningRefusal("unknownGlAccount");

    /// <summary>The GL account has no subledger, so no account stands under it.</summary>
    public sealed record NoSubledger() : OpeningRefusal("noSubledger");

    /// <summary>The GL account is in another currency, which is given.</summary>
    public sealed record WrongCurrency(Currency Currency) : OpeningRefusal("wrongCurrency");

    /// <summary>The account number rule has no serial left.</summary>
    public sealed record NoAccountNumberLeft() : OpeningRefusal("noAccountNumberLeft");
}
