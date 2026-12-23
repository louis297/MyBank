using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>A <c>$ref</c> of the description: all of them are to a place in the same file (CH1 R5).</summary>
public static class Reference
{
    /// <summary>What the node refers to, through as many references as there are, or the node itself when it refers to nothing.</summary>
    public static JsonNode? Follow(JsonObject description, JsonNode? node)
    {
        // A row of references that comes back to itself leads nowhere.
        for (var steps = 0; steps < 20 && JsonText.String((node as JsonObject)?["$ref"]) is { } reference && reference.StartsWith("#/", StringComparison.Ordinal); steps++)
        {
            node = At(description, reference);
        }

        return node;
    }

    private static JsonNode? At(JsonObject description, string reference)
    {
        JsonNode? target = description;
        foreach (var segment in reference[2..].Split('/'))
        {
            target = (target as JsonObject)?[segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)];
        }

        return target;
    }
}
