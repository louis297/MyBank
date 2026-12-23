using System.Diagnostics.CodeAnalysis;

namespace MyBank.Channels.Domain;

/// <summary>
/// The id of a credential (CH7 R7): 32 hexadecimal digits in lower case. It names the credential to an operator, and is
/// no secret.
/// </summary>
public sealed record CredentialId
{
    public const int Length = 32;

    private CredentialId(string text) => Text = text;

    public string Text { get; }

    public static bool TryOf(string? text, [NotNullWhen(true)] out CredentialId? id)
    {
        id = text is { Length: Length } && text.All(char.IsAsciiHexDigitLower) ? new CredentialId(text) : null;
        return id is not null;
    }

    public override string ToString() => Text;
}
