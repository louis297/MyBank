using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>Why a use case of the products refuses (PE1 R7): a reason of the bank's business. A refusal writes nothing.</summary>
public abstract record ProductRefusal
{
    private ProductRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry and on the wire.</summary>
    public string Word { get; }

    /// <summary>The core knows no day count of the word.</summary>
    public sealed record UnknownDayCount() : ProductRefusal("unknownDayCount");

    /// <summary>The chart has no GL account with the number.</summary>
    public sealed record UnknownGlAccount() : ProductRefusal("unknownGlAccount");

    /// <summary>The GL account has no subledger, so no account stands under it.</summary>
    public sealed record NoSubledger() : ProductRefusal("noSubledger");

    /// <summary>Another currency was named than this one: that of the GL account.</summary>
    public sealed record WrongCurrency(Currency Currency) : ProductRefusal("wrongCurrency");
}
