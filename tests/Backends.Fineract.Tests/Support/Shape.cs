using System.Text.Json;

namespace MyBank.Backends.Fineract.Tests.Support;

/// <summary>Holds a response of a real Fineract to the shape of a canned one (CH9 R38, CH4 R51).</summary>
internal static class Shape
{
    /// <summary>Each member is there, wherever the canned response has it, and has the JSON type it has there.</summary>
    public static void AssertIs(JsonElement body, string canned, params string[] members)
    {
        var expected = Canned.Element(Canned.Text(canned));
        foreach (var member in members)
        {
            Assert.That(Kinds(body, member).Distinct(), Is.EquivalentTo(Kinds(expected, member).Distinct()), member);
        }
    }

    /// <summary>The JSON type at a path: <c>a.b</c> goes into a member, and <c>a[]</c> into each element.</summary>
    private static IEnumerable<string> Kinds(JsonElement element, string path)
    {
        if (path.Length == 0)
        {
            return [element.ValueKind.ToString()];
        }

        if (path.StartsWith("[]", StringComparison.Ordinal))
        {
            return element.EnumerateArray().SelectMany(item => Kinds(item, path[2..].TrimStart('.')));
        }

        var end = path.IndexOfAny(['.', '[']);
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(end < 0 ? path : path[..end], out var member)
            ? Kinds(member, end < 0 ? string.Empty : path[end..].TrimStart('.'))
            : ["missing"];
    }
}
