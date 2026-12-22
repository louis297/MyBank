using System.Diagnostics.CodeAnalysis;

namespace MyBank.Payments.Domain;

/// <summary>
/// The id that an operator makes up for a request (CH5 R8): 1 to 35 characters, each a letter, a digit or a hyphen, matched
/// exactly. The same request sent again under it is harmless.
/// </summary>
public sealed record RequestId
{
    private RequestId(string text) => Text = text;

    public string Text { get; }

    public static RequestId Of(string? text) =>
        TryOf(text, out var id)
            ? id
            : throw new ArgumentException("A request id is 1 to 35 characters, each a letter, a digit or a hyphen.", nameof(text));

    public static bool TryOf(string? text, [NotNullWhen(true)] out RequestId? id)
    {
        id = text is not null && ContractText.IsId(text) ? new RequestId(text) : null;
        return id is not null;
    }

    public override string ToString() => Text;
}
