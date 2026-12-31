using System.Diagnostics.CodeAnalysis;
using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>
/// The id that who asks makes up for a request to set tax data (PE4 R13): 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly. The same
/// request sent again under it is harmless.
/// </summary>
public sealed record TaxDataRequestId
{
    private const int Longest = 35;

    private TaxDataRequestId(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether it is one of a taking on (MG5 R16). No operator's request takes one.</summary>
    public bool IsOfATakingOn => Value.StartsWith(TakingOnRequestIds.Prefix, StringComparison.Ordinal);

    /// <summary>The request id of the tax data that a customer brings who is taken on (MG5 R16). It brings it once, and so has one.</summary>
    public static TaxDataRequestId OfATakingOn(CustomerNumber customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        return Of($"{TakingOnRequestIds.Prefix}T-{customer}");
    }

    /// <summary>The id, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out TaxDataRequestId? id)
    {
        id = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-') ? new TaxDataRequestId(text) : null;
        return id is not null;
    }

    /// <summary>The id. Throws when the text is none.</summary>
    public static TaxDataRequestId Of(string text) =>
        TryOf(text, out var id) ? id : throw new ArgumentException($"A request id is 1 to {Longest} letters, digits and hyphens.", nameof(text));

    public override string ToString() => Value;
}
