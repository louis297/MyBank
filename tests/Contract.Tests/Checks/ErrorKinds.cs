using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>An error kind of the description's x-error-kinds, with its statuses, the usual one first (CH1 R9).</summary>
public sealed record ErrorKinds(string Kind, IReadOnlyList<int> Statuses)
{
    /// <summary>The kinds of x-error-kinds in their order, each with the statuses that are whole numbers.</summary>
    public static IReadOnlyList<ErrorKinds> Of(JsonObject description) =>
        description["x-error-kinds"] is JsonObject kinds
            ? [.. kinds.Select(pair => new ErrorKinds(pair.Key, StatusesOf(pair.Value)))]
            : [];

    /// <summary>The values of the open enumeration of the field kind of Error, in their order.</summary>
    public static IReadOnlyList<string>? Listed(JsonObject description) =>
        description["components"]?["schemas"]?["Error"]?["properties"]?["kind"]?["x-extensible-enum"] is JsonArray values
            ? [.. values.Select(JsonText.Of)]
            : null;

    private static List<int> StatusesOf(JsonNode? node) =>
        node is JsonArray array
            ? [.. array.Select(JsonText.Integer).OfType<int>()]
            : [];
}
