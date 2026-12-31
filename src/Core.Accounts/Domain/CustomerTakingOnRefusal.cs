namespace MyBank.Core.Accounts.Domain;

/// <summary>Why a customer is not taken on (MG3 R13). Nothing of it is written.</summary>
public abstract record CustomerTakingOnRefusal
{
    private CustomerTakingOnRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry.</summary>
    public string Word { get; }

    /// <summary>The customer number is in the range from which the core issues (R11).</summary>
    public sealed record CustomerNumberOfTheCore() : CustomerTakingOnRefusal("customerNumberOfTheCore");

    /// <summary>A customer has the number, with another kind or another name.</summary>
    public sealed record CustomerNumberUsed() : CustomerTakingOnRefusal("customerNumberUsed");
}
