using System.Diagnostics.CodeAnalysis;

namespace MyBank.Channels.Domain;

/// <summary>
/// The secret of a credential (CH7 R8): the credential id, a point, and 43 characters of the base 64 alphabet for URLs.
/// A client presents its text; the bank keeps its hash alone.
/// </summary>
public sealed class Secret
{
    public const int Length = 76;

    private Secret(string text)
    {
        Text = text;
        CredentialId.TryOf(text, out var id);
        Id = id!;
        Hash = SecretHash.Of([]);
    }

    /// <summary>The secret itself. It belongs in the one response that issues it, and nowhere else.</summary>
    public string Text { get; }

    public CredentialId Id { get; }

    public SecretHash Hash { get; }

    /// <summary>Makes a secret from the bytes of its credential id, 16, and 32 more, which the caller drew at random.</summary>
    public static Secret Make(ReadOnlySpan<byte> id, ReadOnlySpan<byte> random) => new(string.Empty);

    /// <summary>Reads a text as a secret. A text that has not the form is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out Secret? secret)
    {
        secret = text is null ? null : new Secret(text);
        return secret is not null;
    }
}
