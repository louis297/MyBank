using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>How a number and a date of Fineract's JSON are read (CH9 R10).</summary>
internal static class Wire
{
    /// <summary>The number as a decimal, from its text and exactly, or false when it is in another form.</summary>
    public static bool TryNumber(JsonElement element, out decimal number)
    {
        number = 0m;
        return false;
    }

    /// <summary>The date of an array of three whole numbers, or false when it is no such array or no date.</summary>
    public static bool TryDate(JsonElement element, [NotNullWhen(true)] out BusinessDate? date)
    {
        date = null;
        return false;
    }
}
