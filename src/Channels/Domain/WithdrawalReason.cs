using MyBank.Payments.Domain;

namespace MyBank.Channels.Domain;

/// <summary>Why an operator withdraws a feed, or a corporate customer's use of an account, in the operator's words (CH10 R25).</summary>
public static class WithdrawalReason
{
    /// <summary>How long a reason is at most, in Unicode code points.</summary>
    public const int Longest = 140;

    /// <summary>One line of 1 to 140 characters, as the schema <c>Text</c> of the contract.</summary>
    public static bool Is(string text) => ContractText.IsText(text, Longest);
}
