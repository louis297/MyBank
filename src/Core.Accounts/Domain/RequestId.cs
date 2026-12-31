using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The id that who asks makes up for an opening (CL2 R7): 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly. The
/// same request sent again under it is harmless.
/// </summary>
public sealed record RequestId
{
    /// <summary>What a request id of EOD's begins with (PE3 R20, PE5 R12).</summary>
    public const string PrefixOfEod = "EOD-";

    private const int Longest = 35;

    private RequestId(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether it is one of EOD's own (PE5 R12): it begins with <c>EOD-</c>. No operator's request takes one.</summary>
    public bool IsOfEod => Value.StartsWith(PrefixOfEod, StringComparison.Ordinal);

    /// <summary>Whether it is one of a taking on (MG3 R20): it begins with <c>TKO-</c>. No operator's request takes one.</summary>
    public bool IsOfATakingOn => Value.StartsWith(TakingOnRequestIds.Prefix, StringComparison.Ordinal);

    /// <summary>The id, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out RequestId? id)
    {
        id = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-') ? new RequestId(text) : null;
        return id is not null;
    }

    /// <summary>The id. Throws when the text is none.</summary>
    public static RequestId Of(string text) =>
        TryOf(text, out var id) ? id : throw new ArgumentException($"A request id is 1 to {Longest} letters, digits and hyphens.", nameof(text));

    public override string ToString() => Value;
}
