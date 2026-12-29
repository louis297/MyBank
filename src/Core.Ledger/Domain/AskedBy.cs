using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The name of who asks the ledger for something (ADR 0008 point 11, CL3 R11): an operator's name, or the name of the part of the
/// bank that asks. Nothing decides by it.
/// </summary>
public sealed record AskedBy
{
    private const int Longest = 35;

    private AskedBy(string name) => Name = name;

    /// <summary>Who asks for whatever EOD does (PE3 R6). No operator has this name: bank-api does not start with an operator credential of it (CH2 R56).</summary>
    public static AskedBy Eod { get; } = new("eod");

    public string Name { get; }

    /// <summary>
    /// The name, of 1 to 35 characters, or false when the text is none. A character outside the basic plane takes two of the 35
    /// places of a column, so a name has none.
    /// </summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out AskedBy? askedBy)
    {
        askedBy = text is { Length: >= 1 and <= Longest } && !text.Any(char.IsSurrogate) ? new AskedBy(text) : null;
        return askedBy is not null;
    }

    /// <summary>The name. Throws when the text is none: a mistake of the caller.</summary>
    public static AskedBy Of(string text) =>
        TryOf(text, out var askedBy) ? askedBy : throw new ArgumentException($"The name of who asks is 1 to {Longest} characters.", nameof(text));

    public override string ToString() => Name;
}
