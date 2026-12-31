using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Migration.Domain;

/// <summary>
/// MG9, "Rules": an amount in a package, and in a reconciliation report: a decimal with the zeros at its end taken off, with no point when it is whole, and
/// with <c>-</c> before one below zero. Zero is <c>0</c>.
/// </summary>
internal static class PlainAmount
{
    public static string Text(decimal amount) => throw new NotImplementedException();

    /// <summary>The amount that a text in this form says, or false when the text is in another, or says more digits than a decimal keeps.</summary>
    public static bool TryRead(string text, [NotNullWhen(true)] out decimal? amount) => throw new NotImplementedException();
}
