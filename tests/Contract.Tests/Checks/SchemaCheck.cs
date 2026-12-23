using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R7 and R8: how a schema is written, and how a field is written.</summary>
public static class SchemaCheck
{
    private const string Iso20022 = "iso20022";

    private static readonly HashSet<string> Keywords =
    [
        "type", "properties", "required", "additionalProperties", "items", "minItems", "maxItems", "enum", "const",
        "pattern", "minLength", "maxLength", "minimum", "maximum", "$ref", "description",
        "x-extensible-enum", "x-origin", "x-iso20022",
    ];

    private static readonly string[] Types = ["object", "array", "string", "integer", "boolean"];
    private static readonly string[] Origins = [Iso20022, "rfc9457", "bank"];
    private static readonly string[] StringLimits = ["maxLength", "enum", "const"];

    public static IEnumerable<ContractFailure> Run(VersionFolder version) => version.Description is { } description ? Run(description) : [];

    public static IEnumerable<ContractFailure> Run(Description description)
    {
        if (description.Json is not { } json)
        {
            return [];
        }

        var schemas = json["components"]?["schemas"] as JsonObject ?? [];
        return Every(json, schemas)
            .SelectMany(pair => Schema(schemas, pair.Place, pair.Schema))
            .Concat(Bodies(json, schemas))
            .Select(pair => new ContractFailure(description.Path, pair.Place, pair.What));
    }

    /// <summary>Every schema written in the description, with its place: the named ones, those of headers, and those of routes.</summary>
    private static IEnumerable<(string Place, JsonNode? Schema)> Every(JsonObject json, JsonObject schemas)
    {
        foreach (var (name, schema) in schemas)
        {
            yield return ($"components/schemas/{name}", schema);
        }

        if (json["components"]?["headers"] is JsonObject headers)
        {
            foreach (var (name, header) in headers)
            {
                yield return ($"components/headers/{name}/schema", header?["schema"]);
            }
        }

        foreach (var operation in Operation.All(json))
        {
            if (operation.Json["parameters"] is JsonArray parameters)
            {
                for (var index = 0; index < parameters.Count; index++)
                {
                    if (parameters[index]?["schema"] is { } schema)
                    {
                        yield return ($"{operation.Place}/parameters/{index}/schema", schema);
                    }
                }
            }

            if (operation.Json["requestBody"]?["content"] is JsonObject body)
            {
                foreach (var (media, value) in body)
                {
                    yield return ($"{operation.Place}/requestBody/content/{media}/schema", value?["schema"]);
                }
            }

            if (operation.Json["responses"] is JsonObject responses)
            {
                foreach (var (status, response) in responses)
                {
                    if (response?["content"] is JsonObject content)
                    {
                        foreach (var (media, value) in content)
                        {
                            yield return ($"{operation.Place}/responses/{status}/content/{media}/schema", value?["schema"]);
                        }
                    }
                }
            }
        }
    }

    /// <summary>R7 for one schema and the schemas inside it, and R8 for each of its fields.</summary>
    private static IEnumerable<(string Place, string What)> Schema(JsonObject schemas, string place, JsonNode? node)
    {
        if (node is null)
        {
            yield break;
        }

        if (node is not JsonObject schema)
        {
            yield return (place, "a schema that is not an object");
            yield break;
        }

        foreach (var (keyword, _) in schema.Where(pair => !Keywords.Contains(pair.Key)))
        {
            yield return (place, $"the keyword {keyword}, which a schema of the contract does not use");
        }

        if (schema.ContainsKey("type"))
        {
            var type = JsonText.String(schema["type"]);
            if (type is null)
            {
                yield return (place, $"the type is {JsonText.Of(schema["type"])}: one type, a string, and never null");
            }
            else if (!Types.Contains(type))
            {
                yield return (place, $"the type {type}, which is not one of {string.Join(", ", Types)}");
            }
        }

        if (schema.ContainsKey("enum") && schema.ContainsKey("x-extensible-enum"))
        {
            yield return (place, "both enum and x-extensible-enum: an enumeration is closed or open, never both");
        }

        var properties = schema["properties"] as JsonObject;
        if (schema["required"] is JsonArray required)
        {
            foreach (var name in required.Select(JsonText.String).Where(name => name is null || properties?.ContainsKey(name) != true))
            {
                yield return (place, $"required names {name ?? "a value that is not a name"}, which is not a field of the object");
            }
        }

        if (properties is not null)
        {
            foreach (var (name, field) in properties)
            {
                var fieldPlace = $"{place}/properties/{name}";
                foreach (var failure in Field(schemas, fieldPlace, name, field))
                {
                    yield return failure;
                }

                foreach (var failure in Schema(schemas, fieldPlace, field))
                {
                    yield return failure;
                }
            }
        }

        foreach (var failure in Schema(schemas, $"{place}/items", schema["items"]))
        {
            yield return failure;
        }
    }

    /// <summary>R8, and the limit of R7 on a string that a field holds.</summary>
    private static IEnumerable<(string Place, string What)> Field(JsonObject schemas, string place, string name, JsonNode? node)
    {
        if (node is not JsonObject field)
        {
            yield break;
        }

        if (!Words.IsLowerCamelCase(name))
        {
            yield return (place, $"the field name {name} is not a word in lowerCamelCase");
        }

        if (JsonText.String(field["description"]) is not { Length: > 0 })
        {
            yield return (place, "the field has no description");
        }

        var origin = JsonText.String(field["x-origin"]);
        if (!field.ContainsKey("x-origin"))
        {
            yield return (place, "the field has no x-origin");
        }
        else if (!Origins.Contains(origin))
        {
            yield return (place, $"x-origin is {origin ?? JsonText.Of(field["x-origin"])}, not one of {string.Join(", ", Origins)}");
        }

        if (origin == Iso20022)
        {
            if (field["x-iso20022"] is not JsonArray { Count: > 0 } elements)
            {
                yield return (place, "x-origin is iso20022, and there is no x-iso20022 with at least one entry");
            }
            else
            {
                for (var index = 0; index < elements.Count; index++)
                {
                    if (JsonText.String(elements[index]?["element"]) is not { Length: > 0 })
                    {
                        yield return (place, $"entry {index} of x-iso20022 has no element");
                    }
                }
            }
        }
        else if (field.ContainsKey("x-iso20022"))
        {
            yield return (place, $"x-origin is {origin}, and the field has an x-iso20022");
        }

        var target = ContractSchemas.NameOf(JsonText.String(field["$ref"]));
        foreach (var what in Names(name, target))
        {
            yield return (place, what);
        }

        foreach (var what in Limit(schemas, field, target))
        {
            yield return (place, what);
        }

        if ((JsonText.String(field["type"]) ?? Target(schemas, target, "type")) == "array" && field["items"] is JsonObject items &&
            Limit(schemas, items, ContractSchemas.NameOf(JsonText.String(items["$ref"]))).FirstOrDefault() is { } itemFailure)
        {
            yield return ($"{place}/items", itemFailure);
        }
    }

    /// <summary>A field of a date, an instant or an account number is named for it, and no other field is.</summary>
    private static IEnumerable<string> Names(string name, string? target)
    {
        var dateTime = name.EndsWith("DateTime", StringComparison.Ordinal);
        var date = !dateTime && name.EndsWith("Date", StringComparison.Ordinal);
        if (target == "BusinessDate" && !date)
        {
            yield return $"the field {name} refers to BusinessDate, and its name does not end in Date";
        }

        if (target != "BusinessDate" && date)
        {
            yield return $"the field {name} ends in Date, and it refers to {target ?? "no schema"}, not BusinessDate";
        }

        if (target == "Instant" && !dateTime)
        {
            yield return $"the field {name} refers to Instant, and its name does not end in DateTime";
        }

        if (target != "Instant" && dateTime)
        {
            yield return $"the field {name} ends in DateTime, and it refers to {target ?? "no schema"}, not Instant";
        }

        if (target == "AccountNumber" && name != "accountNumber")
        {
            yield return $"the field {name} refers to AccountNumber, and is not named accountNumber";
        }
    }

    /// <summary>R7: a string has a maxLength, an enum or a const, of its own or through its $ref.</summary>
    private static IEnumerable<string> Limit(JsonObject schemas, JsonObject field, string? target)
    {
        var type = JsonText.String(field["type"]) ?? Target(schemas, target, "type");
        if (type != "string")
        {
            yield break;
        }

        var limited = StringLimits.Any(field.ContainsKey) ||
            (target is not null && schemas[target] is JsonObject referred && StringLimits.Any(referred.ContainsKey));
        if (!limited)
        {
            yield return $"a string with no maxLength, enum or const{(target is null ? string.Empty : $", of its own or through {target}")}";
        }
    }

    private static string? Target(JsonObject schemas, string? target, string keyword) =>
        target is null ? null : JsonText.String(schemas[target]?[keyword]);

    /// <summary>
    /// R7: an object that a request body reaches has additionalProperties false; the schema of a 200 body, and Error,
    /// have no additionalProperties.
    /// </summary>
    private static IEnumerable<(string Place, string What)> Bodies(JsonObject json, JsonObject schemas)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in Operation.All(json))
        {
            if (operation.Json["requestBody"]?["content"]?["application/json"]?["schema"] is { } body)
            {
                foreach (var failure in Reach(schemas, body, $"{operation.Place}/requestBody", operation.Place, reached))
                {
                    yield return failure;
                }
            }
        }

        var open = Operation.All(json).Select(operation => operation.ResultSchema).OfType<string>().Append("Error").Distinct();
        foreach (var name in open.Where(name => schemas[name] is JsonObject schema && schema.ContainsKey("additionalProperties")))
        {
            yield return ($"components/schemas/{name}", "additionalProperties in the schema of a 200 body or of Error, which leaves a response open");
        }
    }

    private static IEnumerable<(string Place, string What)> Reach(JsonObject schemas, JsonNode? node, string place, string operation, HashSet<string> reached)
    {
        if (node is not JsonObject schema)
        {
            yield break;
        }

        if (ContractSchemas.NameOf(JsonText.String(schema["$ref"])) is { } name)
        {
            if (reached.Add(name))
            {
                foreach (var failure in Reach(schemas, schemas[name], $"components/schemas/{name}", operation, reached))
                {
                    yield return failure;
                }
            }
        }

        if (schema["properties"] is JsonObject properties)
        {
            if (schema["additionalProperties"] is not JsonValue closed || closed.GetValueKind() != JsonValueKind.False)
            {
                yield return (place, $"an object that the request body of {operation} reaches, without additionalProperties: false");
            }

            foreach (var (field, value) in properties)
            {
                foreach (var failure in Reach(schemas, value, $"{place}/properties/{field}", operation, reached))
                {
                    yield return failure;
                }
            }
        }

        foreach (var failure in Reach(schemas, schema["items"], $"{place}/items", operation, reached))
        {
            yield return failure;
        }
    }
}
