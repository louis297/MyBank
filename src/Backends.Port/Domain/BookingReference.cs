using System.Diagnostics.CodeAnalysis;

namespace MyBank.Backends.Port.Domain;

/// <summary>
/// The bank's own reference for one booking that it asks a backend to make (CH4 R16 and R31): <c>MB-</c> and 32
/// hexadecimal digits in lower case. It is matched exactly, and is never shown to a client.
/// </summary>
public sealed record BookingReference
{
    public const string Prefix = "MB-";
    public const int Digits = 32;

    private BookingReference(string text) => Text = text;

    public string Text { get; }

    public static BookingReference Of(string? text) =>
        TryOf(text, out var reference)
            ? reference
            : throw new ArgumentException($"A booking reference is {Prefix} and {Digits} hexadecimal digits in lower case.", nameof(text));

    public static bool TryOf(string? text, [NotNullWhen(true)] out BookingReference? reference)
    {
        reference = text is not null
            && text.Length == Prefix.Length + Digits
            && text.StartsWith(Prefix, StringComparison.Ordinal)
            && text.AsSpan(Prefix.Length).IndexOfAnyExcept("0123456789abcdef") < 0
                ? new BookingReference(text)
                : null;
        return reference is not null;
    }

    public override string ToString() => Text;
}
