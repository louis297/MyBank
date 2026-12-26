using MyBank.Primitives;

namespace MyBank.Core.Interest.Protection.Domain;

/// <summary>What the protection rule says of an account (PE7 R2).</summary>
public abstract record DepositOfAnAccount
{
    /// <summary>The letters and digits of a word at most.</summary>
    private const int LongestWord = 20;

    private DepositOfAnAccount()
    {
    }

    /// <summary>The scheme does not protect it, for a reason that is a word of the rule's own.</summary>
    public sealed record NotProtected : DepositOfAnAccount
    {
        public NotProtected(string reason) =>
            Reason = reason is { Length: >= 1 and <= LongestWord } && reason.All(char.IsAsciiLetterOrDigit)
                ? reason
                : throw new ArgumentException($"The reason of an account that is not protected is a word of 1 to {LongestWord} letters and digits.", nameof(reason));

        /// <summary>1 to 20 letters and digits.</summary>
        public string Reason { get; }
    }

    /// <summary>The scheme protects it.</summary>
    /// <param name="Principal">What counts of its balance.</param>
    /// <param name="Interest">What counts of its accrued interest.</param>
    public sealed record Protected(Money Principal, Money Interest) : DepositOfAnAccount
    {
        /// <summary>What counts of the account: the two added up.</summary>
        public Money Amount => Principal + Interest;
    }
}
