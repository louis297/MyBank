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

    public static BookingReference Of(string? text) => throw new NotImplementedException();

    public static bool TryOf(string? text, [NotNullWhen(true)] out BookingReference? reference) => throw new NotImplementedException();

    public override string ToString() => Text;
}
