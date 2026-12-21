using System.Diagnostics.CodeAnalysis;

namespace MyBank.Primitives;

/// <summary>
/// A currency the bank knows (ADR 0004 points 1 to 4, CH2 R1): a code and the number of decimal places of its minor
/// unit. One is made only from a code of the table below, matched exactly. There is no currency without a code.
/// </summary>
public sealed class Currency : IEquatable<Currency>
{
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
    public static Currency FromCode(string? code) => throw new NotImplementedException();

    /// <summary>The currency of the code, or false when the code is not one of the table.</summary>
    public static bool TryFromCode(string? code, [NotNullWhen(true)] out Currency? currency) => throw new NotImplementedException();

    public bool Equals(Currency? other) => throw new NotImplementedException();

    public override bool Equals(object? obj) => Equals(obj as Currency);

    public override int GetHashCode() => throw new NotImplementedException();

    public override string ToString() => Code;

    public static bool operator ==(Currency? left, Currency? right) => Equals(left, right);

    public static bool operator !=(Currency? left, Currency? right) => !Equals(left, right);
}
