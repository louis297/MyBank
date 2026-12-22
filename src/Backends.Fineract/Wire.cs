using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>How a number and a date of Fineract's JSON are read (CH9 R10).</summary>
internal static class Wire
{
    /// <summary>The most digits a decimal holds without rounding, whatever they are.</summary>
    private const int MostDigits = 28;

    /// <summary>The number as a decimal, from its text and exactly, or false when it is in another form.</summary>
    public static bool TryNumber(JsonElement element, out decimal number)
    {
        number = 0m;
        if (element.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        // JSON has already refused everything but an optional minus, digits, an optional point with digits, and an exponent.
        var text = element.GetRawText();
        return text.All(c => char.IsAsciiDigit(c) || c is '-' or '.')
            && text.Count(char.IsAsciiDigit) <= MostDigits
            && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>The date of an array of three whole numbers, or false when it is no such array or no date.</summary>
    public static bool TryDate(JsonElement element, [NotNullWhen(true)] out BusinessDate? date)
    {
        date = null;
        return element.ValueKind == JsonValueKind.Array
            && element.GetArrayLength() == 3
            && TryWhole(element[0], out var year)
            && TryWhole(element[1], out var month)
            && TryWhole(element[2], out var day)
            && BusinessDate.TryOf(year, month, day, out date);
    }

    private static bool TryWhole(JsonElement element, out int number)
    {
        number = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out number);
    }
}
