using System.Globalization;
using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// Reading the fields of Fineract's answers for <c>book</c>: a number as a decimal from its text, exactly (LG3 R26),
/// and a date as an array of three numbers or as <c>yyyy-MM-dd</c> text.
/// </summary>
internal static class Json
{
    public static JsonElement? Property(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } found && found.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value
            : null;

    public static string? Text(JsonElement? element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static long? Long(JsonElement? element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? number : null;

    public static decimal? Decimal(JsonElement? element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDecimal(out var number) ? number : null;

    public static bool? Bool(JsonElement? element, string name) => Property(element, name)?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    public static DateOnly? Date(JsonElement? element, string name)
    {
        switch (Property(element, name))
        {
            case { ValueKind: JsonValueKind.String } text:
                return DateOnly.TryParseExact(text.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? date
                    : null;
            case { ValueKind: JsonValueKind.Array } array when array.GetArrayLength() == 3
                && array.EnumerateArray().All(part => part.ValueKind == JsonValueKind.Number && part.TryGetInt32(out _)):
                try
                {
                    return new DateOnly(array[0].GetInt32(), array[1].GetInt32(), array[2].GetInt32());
                }
                catch (ArgumentOutOfRangeException)
                {
                    return null;
                }

            default:
                return null;
        }
    }

    /// <summary>A field as Fineract holds it, for a report: its text, its JSON, or "nothing".</summary>
    public static string Held(JsonElement? element, string name) => Property(element, name) switch
    {
        null => "nothing",
        { ValueKind: JsonValueKind.String } text => text.GetString()!,
        { } other => other.GetRawText(),
    };
}
