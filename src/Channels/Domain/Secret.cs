using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace MyBank.Channels.Domain;

/// <summary>
/// The secret of a credential (CH7 R8): the credential id, a point, and 43 characters of the base 64 alphabet for URLs.
/// A client presents its text; the bank keeps its hash alone.
/// </summary>
public sealed class Secret
{
    public const int Length = 76;

    private Secret(CredentialId id, string text)
    {
        Id = id;
        Text = text;

        // The text itself is hashed, one byte for each character. It is never decoded: two texts can decode alike.
        Hash = SecretHash.Of(SHA256.HashData(Encoding.ASCII.GetBytes(text)));
    }

    /// <summary>The secret itself. It belongs in the one response that issues it, and nowhere else.</summary>
    public string Text { get; }

    public CredentialId Id { get; }

    public SecretHash Hash { get; }

    /// <summary>Makes a secret from the bytes of its credential id, 16, and 32 more, which the caller drew at random.</summary>
    public static Secret Make(ReadOnlySpan<byte> id, ReadOnlySpan<byte> random)
    {
        if (id.Length != 16 || random.Length != 32)
        {
            throw new ArgumentException("A secret is made from 16 bytes and 32 bytes.");
        }

        var text = $"{Convert.ToHexStringLower(id)}.{Base64Url.EncodeToString(random)}";
        return TryOf(text, out var secret) ? secret : throw new InvalidOperationException("What was made has not the form of a secret.");
    }

    /// <summary>Reads a text as a secret. A text that has not the form is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out Secret? secret)
    {
        secret = text is { Length: Length }
            && CredentialId.TryOf(text[..CredentialId.Length], out var id)
            && text[CredentialId.Length] == '.'
            && text[(CredentialId.Length + 1)..].All(IsOfTheAlphabet)
                ? new Secret(id, text)
                : null;
        return secret is not null;
    }

    /// <summary>What a log entry may hold of a secret: its credential id.</summary>
    public override string ToString() => $"the secret of {Id}";

    private static bool IsOfTheAlphabet(char character) => char.IsAsciiLetterOrDigit(character) || character is '-' or '_';
}
