using System.Diagnostics.CodeAnalysis;

namespace MyBank.Primitives;

/// <summary>
/// A currency the bank knows (ADR 0004 points 1 to 4, CH2 R1): a code and the number of decimal places of its minor
/// unit. One is made only from a code of the table below, matched exactly. There is no currency without a code.
/// </summary>
public sealed class Currency : IEquatable<Currency>
{
    private static readonly Dictionary<string, Currency> Table = new[]
    {
        new Currency("NZD", 2),
        new Currency("USD", 2),
        new Currency("JPY", 0),
        new Currency("KWD", 3),
    }.ToDictionary(currency => currency.Code, StringComparer.Ordinal);

    private Currency(string code, int decimalPlaces)
    {
        Code = code;
        DecimalPlaces = decimalPlaces;
    }

    /// <summary>The code, as ISO 4217 writes it: three capital letters.</summary>
    public string Code { get; }

    /// <summary>The number of decimal places of the minor unit.</summary>
    public int DecimalPlaces { get; }

    /// <summary>The currency of the code. Throws when the code is not one of the table.</summary>
    public static Currency FromCode(string? code) =>
        TryFromCode(code, out var currency)
            ? currency
            : throw new ArgumentException("The code is not one of a currency the bank knows.", nameof(code));

    /// <summary>The currency of the code, or false when the code is not one of the table.</summary>
    public static bool TryFromCode(string? code, [NotNullWhen(true)] out Currency? currency)
    {
        currency = null;
        return code is not null && Table.TryGetValue(code, out currency);
    }

    public bool Equals(Currency? other) => other is not null && string.Equals(Code, other.Code, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as Currency);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Code);

    public override string ToString() => Code;

    public static bool operator ==(Currency? left, Currency? right) => Equals(left, right);

    public static bool operator !=(Currency? left, Currency? right) => !Equals(left, right);
}
