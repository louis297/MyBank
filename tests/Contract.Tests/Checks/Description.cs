using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.OpenApi.Reader;
using Microsoft.OpenApi.YamlReader;
using SharpYaml;
using SharpYaml.Serialization;

namespace MyBank.Contract.Tests;

/// <summary>
/// The contract description, read twice (CH1 R26): as plain JSON, from which the checks take everything as it is
/// written, and as an OpenAPI document, whose reader says whether it is valid.
/// </summary>
public sealed class Description
{
    private Description(string path, JsonObject? json, string? unreadable, IReadOnlyList<(string Pointer, string Message)> diagnostics)
    {
        Path = path;
        Json = json;
        Unreadable = unreadable;
        ReaderProblems = diagnostics;
    }

    /// <summary>The path from the root.</summary>
    public string Path { get; }

    /// <summary>The description as JSON, or null when it could not be read as an object.</summary>
    public JsonObject? Json { get; }

    /// <summary>Why the description could not be read, or null.</summary>
    public string? Unreadable { get; }

    /// <summary>Each error and each warning of the OpenAPI reader: where, and what.</summary>
    public IReadOnlyList<(string Pointer, string Message)> ReaderProblems { get; }

    /// <summary>The info.version, as it is written.</summary>
    public string? Version => Json?["info"]?["version"] is JsonValue value ? JsonText.Of(value) : null;

    public static Description Read(string root, string path)
    {
        JsonNode? node;
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(File.ReadAllText(System.IO.Path.Combine(root, path))));
            node = stream.Documents.Count == 1 ? YamlConverter.ToJsonNode(stream.Documents[0]) : null;
        }
        catch (Exception error) when (error is YamlException or InvalidOperationException or ArgumentException)
        {
            return new Description(path, null, error.Message, []);
        }

        if (node is not JsonObject json)
        {
            return new Description(path, null, "it is not one YAML document whose top level is a mapping", []);
        }

        var settings = new OpenApiReaderSettings();
        settings.AddYamlReader();
        var problems = new List<(string, string)>();
        try
        {
            var diagnostic = OpenApiYamlReader.Read(json.DeepClone(), new Uri("file:///openapi.yaml"), settings).Diagnostic;
            if (diagnostic is not null)
            {
                problems.AddRange(diagnostic.Errors.Select(error => (error.Pointer ?? string.Empty, $"the OpenAPI reader reports an error: {error.Message}")));
                problems.AddRange(diagnostic.Warnings.Select(warning => (warning.Pointer ?? string.Empty, $"the OpenAPI reader reports a warning: {warning.Message}")));
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            problems.Add((string.Empty, $"the OpenAPI reader failed: {error.Message}"));
        }

        return new Description(path, json, null, problems);
    }
}

/// <summary>Small helpers to read the JSON of the description.</summary>
public static class JsonText
{
    /// <summary>A scalar as the text it holds; any other node as its JSON.</summary>
    public static string Of(JsonNode? node) => node switch
    {
        null => "null",
        JsonValue value when value.GetValueKind() == JsonValueKind.String => value.GetValue<string>(),
        _ => node.ToJsonString(),
    };

    /// <summary>A whole number that fits an int, or null when the node is not one.</summary>
    public static int? Integer(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number &&
        int.TryParse(value.ToJsonString(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>A string value, or null when the node is not a string.</summary>
    public static string? String(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
}
