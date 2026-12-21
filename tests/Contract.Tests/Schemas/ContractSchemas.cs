using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using LateApexEarlySpeed.Json.Schema;
using LateApexEarlySpeed.Json.Schema.Common;

namespace MyBank.Contract.Tests;

/// <summary>
/// The schemas of a description as JSON Schema 2020-12 (CH1 R26), in the reading the description has and in the
/// closed reading: there every object that has properties allows no other property, and every open enumeration
/// allows only the values it lists.
/// </summary>
public sealed class ContractSchemas
{
    public const string SchemasPrefix = "#/components/schemas/";
    private const string DefsPrefix = "#/$defs/";

    private readonly JsonObject _open;
    private readonly JsonObject _closed;
    private readonly ConcurrentDictionary<(string Schema, bool Closed), Lazy<(JsonValidator? Validator, string? Problem)>> _validators = new();

    private ContractSchemas(JsonObject schemas)
    {
        _open = schemas;
        _closed = (JsonObject)schemas.DeepClone();
        foreach (var (_, schema) in _closed)
        {
            Close(schema);
        }
    }

    public static ContractSchemas Of(JsonObject description)
    {
        var schemas = description["components"]?["schemas"] is JsonObject found ? (JsonObject)found.DeepClone() : [];
        RewriteRefs(schemas);
        return new ContractSchemas(schemas);
    }

    /// <summary>The real description of major version 1.</summary>
    public static ContractSchemas Real() =>
        Of(Description.Read(RepositoryRoot.Find(), ContractPaths.Description(1)).Json!);

    /// <summary>The name of the schema that a $ref of the description names, or null when it names none in components/schemas.</summary>
    public static string? NameOf(string? reference) =>
        reference is not null && reference.StartsWith(SchemasPrefix, StringComparison.Ordinal) ? reference[SchemasPrefix.Length..] : null;

    /// <summary>What is wrong with a JSON value under the named schema of components/schemas: nothing when it is valid.</summary>
    public IReadOnlyList<string> Validate(string schema, string json, bool closed = false)
    {
        if (!(closed ? _closed : _open).ContainsKey(schema))
        {
            return [$"there is no schema {schema}"];
        }

        var (validator, problem) = _validators.GetOrAdd((schema, closed), key => new Lazy<(JsonValidator?, string?)>(() => Make(key.Schema, key.Closed))).Value;
        if (validator is null)
        {
            return [problem!];
        }

        try
        {
            ValidationResult result;
            lock (validator)
            {
                result = validator.Validate(json, new JsonSchemaOptions { OutputFormat = OutputFormat.List });
            }

            return result.IsValid
                ? []
                : [.. result.ValidationErrors.Select(error => $"at '{error.InstanceLocation}': {error.Keyword}: {error.ErrorMessage}")];
        }
        catch (JsonException error)
        {
            return [$"not JSON: {error.Message}"];
        }
    }

    private (JsonValidator?, string?) Make(string schema, bool closed)
    {
        var document = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["$defs"] = (closed ? _closed : _open).DeepClone(),
            ["$ref"] = DefsPrefix + schema,
        };
        try
        {
            return (new JsonValidator(document.ToJsonString()), null);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return (null, $"the schema {schema} cannot be used: {error.Message}");
        }
    }

    private static void RewriteRefs(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject json:
                if (JsonText.String(json["$ref"]) is { } reference && reference.StartsWith(SchemasPrefix, StringComparison.Ordinal))
                {
                    json["$ref"] = DefsPrefix + reference[SchemasPrefix.Length..];
                }

                foreach (var (_, value) in json)
                {
                    RewriteRefs(value);
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    RewriteRefs(item);
                }

                break;
        }
    }

    /// <summary>The closed reading of one schema and of the schemas inside it.</summary>
    private static void Close(JsonNode? node)
    {
        if (node is not JsonObject schema)
        {
            return;
        }

        if (schema["properties"] is JsonObject properties)
        {
            if (!schema.ContainsKey("additionalProperties"))
            {
                schema["additionalProperties"] = false;
            }

            foreach (var (_, property) in properties)
            {
                Close(property);
            }
        }

        if (schema["x-extensible-enum"] is JsonArray values && !schema.ContainsKey("enum"))
        {
            schema["enum"] = values.DeepClone();
        }

        Close(schema["items"]);
    }
}
