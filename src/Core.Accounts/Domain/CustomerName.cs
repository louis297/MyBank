using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The name of a customer (CL2 R5), kept as it was given. A person has one name too. Nothing matches it, and nothing decides by it. No
/// log entry holds one (R15).
/// </summary>
public sealed record CustomerName
{
    /// <summary>The most characters, counted in Unicode code points, as ADR 0006 point 58 counts a text.</summary>
    public const int Longest = 140;

    private CustomerName(string value) => Value = value;

    public string Value { get; }

    /// <summary>The name, of 1 to 140 characters and none a control character, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out CustomerName? name)
    {
        name = IsName(text) ? new CustomerName(text!) : null;
        return name is not null;
    }

    /// <summary>The name. Throws when the text is none.</summary>
    public static CustomerName Of(string text) =>
        TryOf(text, out var name) ? name : throw new ArgumentException($"The name of a customer is 1 to {Longest} characters, none a control character.", nameof(text));

    public override string ToString() => Value;

    /// <summary>Whether it is so many characters, none of them a control character, and none half of one.</summary>
    private static bool IsName(string? text)
    {
        var rest = text.AsSpan();
        var length = 0;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var units) != OperationStatus.Done || Rune.IsControl(rune) || ++length > Longest)
            {
                return false;
            }

            rest = rest[units..];
        }

        return length > 0;
    }
}
