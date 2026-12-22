using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>How the members of Fineract's JSON are read, and a number and a date among them (CH9 R10).</summary>
internal static class Wire
{
    /// <summary>The most digits a decimal holds without rounding, whatever they are.</summary>
    private const int MostDigits = 28;

    /// <summary>The member at a path of names, or null when one of them is missing.</summary>
    public static JsonElement? Member(JsonElement element, params ReadOnlySpan<string> path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return element;
    }

    /// <summary>The text at a path of names, or null when it is missing or no text.</summary>
    public static string? Text(JsonElement element, params ReadOnlySpan<string> path) =>
        Member(element, path) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    /// <summary>The id at a path of names, a whole number above zero, or null when it is missing or none.</summary>
    public static long? Id(JsonElement element, params ReadOnlySpan<string> path) =>
        Member(element, path) is { ValueKind: JsonValueKind.Number } id && id.TryGetInt64(out var number) && number > 0 ? number : null;

    /// <summary>The date at a path of names, or null when it is missing or no date.</summary>
    public static BusinessDate? Date(JsonElement element, params ReadOnlySpan<string> path) =>
        Member(element, path) is { } member && TryDate(member, out var date) ? date : null;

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
