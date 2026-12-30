using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R5, R12, R13: Fineract's business date, as read, and the one request that sets it. That request is sent in two
/// places only: by opening, once, on a Fineract that has no business date, and as the move of an advance.
/// </summary>
public static class BusinessDates
{
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>Fineract's business date, or null when it has none.</summary>
    internal static Task<DateOnly?> Read(FineractClient client) => Read(client, "BUSINESS_DATE");

    /// <summary>LG5 R3: the latest business date that Fineract has closed, or null when it has none.</summary>
    internal static Task<DateOnly?> ReadClosed(FineractClient client) => Read(client, "COB_DATE");

    private static async Task<DateOnly?> Read(FineractClient client, string type)
    {
        var dates = await Requests.Get(client, "/businessdate");
        var entry = dates.ValueKind == JsonValueKind.Array
            ? dates.EnumerateArray().FirstOrDefault(entry => Json.Text(entry, "type") == type)
            : default;
        return Json.Date(entry, "date");
    }

    /// <summary>
    /// Sends <c>POST /businessdate</c> with the type <c>BUSINESS_DATE</c> and <paramref name="date"/>. The answer must
    /// carry that date. Fineract moves its close-of-business date itself: no <c>COB_DATE</c> is ever sent.
    /// </summary>
    internal static async Task Set(FineractClient client, DateOnly date, Func<string, Exception?, ToolingException> stopped)
    {
        var body = new JsonObject
        {
            ["type"] = "BUSINESS_DATE",
            ["date"] = Text(date),
            ["dateFormat"] = DateFormat,
            ["locale"] = "en",
        };
        var answer = await Requests.Write(client, HttpMethod.Post, "/businessdate", body, stopped);
        if (Json.Date(answer, "date") != date)
        {
            throw stopped($"POST /businessdate: Fineract's answer carries the date {Json.Held(answer, "date")}, not {Text(date)}.", null);
        }
    }

    public static string Text(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);
}
