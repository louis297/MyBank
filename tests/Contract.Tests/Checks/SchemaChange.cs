using System.Globalization;
using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH10 R36, for schemas: what of a schema breaks a client, in a request and in a response. A schema with a name is read once
/// for each of the two, however many references lead to it, and a finding in it has its name as its place.
/// </summary>
public sealed class SchemaChange(JsonObject landed, JsonObject described)
{
    private static readonly string[] Greatest = ["maxLength", "maxItems", "maximum"];
    private static readonly string[] Least = ["minLength", "minItems", "minimum"];

    private readonly HashSet<(bool InRequest, string Landed, string Described)> _read = [];

    /// <summary>What a request must keep to is not narrower than it was.</summary>
    public IEnumerable<(string Place, string What)> InRequest(string place, JsonNode? old, JsonNode? now) => Compare(true, place, old, now);

    /// <summary>What a response promises is not wider than it was.</summary>
    public IEnumerable<(string Place, string What)> InResponse(string place, JsonNode? old, JsonNode? now) => Compare(false, place, old, now);

    private List<(string Place, string What)> Compare(bool inRequest, string place, JsonNode? oldNode, JsonNode? nowNode)
    {
        var (old, now) = (oldNode as JsonObject ?? [], nowNode as JsonObject ?? []);
        var (oldName, nowName) = (NameOf(old), NameOf(now));
        var findings = new List<(string, string)>();
        if (oldName is not null && oldName == nowName)
        {
            // Both refer to one schema: what changed in it is found there, once, and here only what is written beside the reference.
            if (_read.Add((inRequest, oldName, nowName)))
            {
                findings.AddRange(Compare(inRequest, $"components/schemas/{oldName}", SchemaOf(landed, oldName), SchemaOf(described, nowName)));
            }

            if (!old.Where(Judged).Select(Text).Order(StringComparer.Ordinal).SequenceEqual(now.Where(Judged).Select(Text).Order(StringComparer.Ordinal)))
            {
                var behind = Whole(landed, SchemaOf(landed, oldName));
                findings.AddRange(Keywords(inRequest, place, Beside(old, behind), Beside(now, behind)));
            }

            return findings;
        }

        if ((oldName is null && nowName is null) || _read.Add((inRequest, oldName ?? place, nowName ?? place)))
        {
            findings.AddRange(Keywords(inRequest, place, Whole(landed, old), Whole(described, now)));
        }

        return findings;
    }

    /// <summary>Compares two schemas that have no reference of their own left.</summary>
    private IEnumerable<(string Place, string What)> Keywords(bool inRequest, string place, JsonObject old, JsonObject now)
    {
        var side = inRequest ? "a request" : "a response";
        if (JsonText.String(old["type"]) is var type && JsonText.String(now["type"]) is var newType && type != newType)
        {
            yield return (place, $"in {side} the type is {newType ?? "any"}, and it was {type ?? "any"}");
        }

        foreach (var what in Limits(inRequest, old, now).Concat(inRequest ? ValuesOfRequest(old, now) : ValuesOfResponse(old, now)))
        {
            yield return (place, $"in {side} {what}");
        }

        if (inRequest && IsFalse(now["additionalProperties"]) && !IsFalse(old["additionalProperties"]))
        {
            yield return (place, "in a request the object is closed, with additionalProperties: false, and it was not");
        }

        foreach (var finding in Fields(inRequest, side, place, old, now))
        {
            yield return finding;
        }

        if (old.ContainsKey("items") || now.ContainsKey("items"))
        {
            foreach (var finding in Compare(inRequest, $"{place}/items", old["items"], now["items"]))
            {
                yield return finding;
            }
        }
    }

    private IEnumerable<(string Place, string What)> Fields(bool inRequest, string side, string place, JsonObject old, JsonObject now)
    {
        var (fields, newFields) = (old["properties"] as JsonObject ?? [], now["properties"] as JsonObject ?? []);
        var (required, newRequired) = (Names(old["required"]), Names(now["required"]));
        foreach (var (name, field) in fields)
        {
            var fieldPlace = $"{place}/properties/{name}";
            if (!newFields.TryGetPropertyValue(name, out var newField))
            {
                yield return (fieldPlace, $"the field of {side} is gone");
                continue;
            }

            if (!inRequest && required.Contains(name) && !newRequired.Contains(name))
            {
                yield return (fieldPlace, "the field is no longer in required: a response may lack what it always had");
            }

            foreach (var finding in Compare(inRequest, fieldPlace, field, newField))
            {
                yield return finding;
            }
        }

        foreach (var name in inRequest ? newRequired.Except(required) : [])
        {
            yield return ($"{place}/properties/{name}", "the field is new in required: a request must now have it");
        }
    }

    private static IEnumerable<string> Limits(bool inRequest, JsonObject old, JsonObject now)
    {
        foreach (var keyword in Greatest.Concat(Least))
        {
            var (before, after) = (Number(old[keyword]), Number(now[keyword]));
            var (narrower, wider) = Greatest.Contains(keyword) ? (after < before, after > before) : (after > before, after < before);
            var breaks = inRequest ? after is not null && (before is null || narrower) : before is not null && (after is null || wider);
            if (breaks)
            {
                yield return $"{keyword} is {Written(now[keyword])}, and it was {Written(old[keyword])}";
            }
        }

        var (pattern, newPattern) = (JsonText.String(old["pattern"]), JsonText.String(now["pattern"]));
        if (pattern != newPattern && (inRequest ? newPattern : pattern) is not null)
        {
            yield return $"pattern is {newPattern ?? "gone"}, and it was {pattern ?? "none"}";
        }
    }

    /// <summary>A request may send every value that it could.</summary>
    private static IEnumerable<string> ValuesOfRequest(JsonObject old, JsonObject now)
    {
        if (Values(now) is not { } allowed)
        {
            yield break;
        }

        if (Values(old) is not { } before)
        {
            yield return $"there is a new {(now.ContainsKey("const") ? "const" : "enum")}: {string.Join(", ", allowed)}";
            yield break;
        }

        foreach (var value in before.Except(allowed))
        {
            yield return $"the value {value} of the {(old.ContainsKey("const") ? "const" : "enum")} is gone";
        }
    }

    /// <summary>A response holds no value that a client could not expect, and an open enumeration loses none.</summary>
    private static IEnumerable<string> ValuesOfResponse(JsonObject old, JsonObject now)
    {
        const string open = "x-extensible-enum";
        if (Values(old) is { } before)
        {
            var keyword = old.ContainsKey("const") ? "const" : "enum";
            if (Values(now) is { } after)
            {
                foreach (var value in after.Except(before))
                {
                    yield return $"the value {value} is new, and the {keyword} was {string.Join(", ", before)}";
                }
            }
            else
            {
                yield return now.ContainsKey(open) ? $"there is an {open} where there was {keyword}" : $"the {keyword} is gone";
            }
        }

        if (old[open] is JsonArray values)
        {
            var known = (now[open] as JsonArray ?? []).Select(JsonText.Of).Concat(Values(now) ?? []).ToHashSet();
            foreach (var value in values.Select(JsonText.Of).Where(value => !known.Contains(value)))
            {
                yield return $"the value {value} of the {open} is gone";
            }
        }
    }

    /// <summary>The values that a closed schema allows, or null when it allows any.</summary>
    private static List<string>? Values(JsonObject schema) =>
        schema.ContainsKey("const") ? [JsonText.Of(schema["const"])]
        : schema["enum"] is JsonArray values ? [.. values.Select(JsonText.Of)]
        : null;

    /// <summary>A schema with what is behind its references: both hold, what is written beside a reference and what it leads to.</summary>
    private static JsonObject Whole(JsonObject description, JsonNode? node, int depth = 0)
    {
        var schema = node as JsonObject ?? [];
        return NameOf(schema) is { } name && depth < 20 ? Beside(schema, Whole(description, SchemaOf(description, name), depth + 1)) : schema;
    }

    /// <summary>What a schema and the one behind its reference say together: the narrower limit of the two, and every field of both.</summary>
    private static JsonObject Beside(JsonObject schema, JsonObject behind)
    {
        var whole = behind.DeepClone().AsObject();
        foreach (var (keyword, value) in schema.Where(pair => pair.Key != "$ref"))
        {
            var (own, other) = (Number(value), Number(whole[keyword]));
            if ((Greatest.Contains(keyword) && other < own) || (Least.Contains(keyword) && other > own))
            {
                continue;
            }

            whole[keyword] = (keyword, value, whole[keyword]) switch
            {
                ("required", JsonArray mine, JsonArray theirs) => new JsonArray([.. Names(mine).Union(Names(theirs)).Select(name => (JsonNode)name)]),
                ("properties", JsonObject mine, JsonObject theirs) => new JsonObject(theirs.Where(pair => !mine.ContainsKey(pair.Key)).Concat(mine)
                    .Select(pair => KeyValuePair.Create(pair.Key, pair.Value?.DeepClone()))),
                _ => value?.DeepClone(),
            };
        }

        return whole;
    }

    private static string? NameOf(JsonObject schema) => ContractSchemas.NameOf(JsonText.String(schema["$ref"]));

    private static JsonNode? SchemaOf(JsonObject description, string name) => description["components"]?["schemas"]?[name];

    /// <summary>Whether the check judges by a keyword: not by a text for a person, nor by where a field comes from.</summary>
    private static bool Judged(KeyValuePair<string, JsonNode?> keyword) => keyword.Key is not ("description" or "x-origin" or "x-iso20022" or "$ref");

    private static string Text(KeyValuePair<string, JsonNode?> keyword) => $"{keyword.Key}: {JsonText.Of(keyword.Value)}";

    private static string Written(JsonNode? value) => value is null ? "none" : JsonText.Of(value);

    private static HashSet<string> Names(JsonNode? node) => [.. (node as JsonArray ?? []).Select(JsonText.String).OfType<string>()];

    private static decimal? Number(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == System.Text.Json.JsonValueKind.Number &&
        decimal.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static bool IsFalse(JsonNode? node) => node is JsonValue value && value.GetValueKind() == System.Text.Json.JsonValueKind.False;
}
