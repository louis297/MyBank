using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R5 and R6: the description is one valid OpenAPI document, and every route is written alike.</summary>
public static partial class DocumentCheck
{
    private const string OpenApiVersion = "3.1.1";
    private const string JsonMedia = "application/json";
    private const string DocumentMedia = "application/xml";
    private const string Message = "x-iso20022-message";
    private const string Elements = "x-iso20022-elements";
    private const string ErrorResponse = "#/components/responses/Error";
    private static readonly string[] Responses = ["200", "default"];
    private static readonly string[] ResultHeaders = ["MyBank-Contract-Version", "Cache-Control"];
    private static readonly string[] ParameterPlaces = ["path", "query"];

    public static IEnumerable<ContractFailure> Run(VersionFolder version)
    {
        if (version.Description is not { } description)
        {
            return [];
        }

        if (description.Json is not { } json)
        {
            return [new ContractFailure(description.Path, string.Empty, $"the description cannot be read: {description.Unreadable}")];
        }

        return Document(description, json, version.Major).Concat(Routes(description.Path, json));
    }

    /// <summary>R5.</summary>
    private static IEnumerable<ContractFailure> Document(Description description, JsonObject json, int major)
    {
        var file = description.Path;
        if (JsonText.String(json["openapi"]) is var openapi && openapi != OpenApiVersion)
        {
            yield return new ContractFailure(file, "openapi", $"openapi is {openapi ?? JsonText.Of(json["openapi"])}, not {OpenApiVersion}");
        }

        foreach (var (pointer, message) in description.ReaderProblems)
        {
            yield return new ContractFailure(file, pointer, message);
        }

        foreach (var (place, reference) in References(json, string.Empty))
        {
            if (!reference.StartsWith("#/", StringComparison.Ordinal))
            {
                yield return new ContractFailure(file, place, $"a $ref to {reference}, which is not in this file");
            }
        }

        if (json.ContainsKey("servers"))
        {
            yield return new ContractFailure(file, "servers", "the description names a host: it has servers");
        }

        if (json.ContainsKey("webhooks"))
        {
            yield return new ContractFailure(file, "webhooks", "the description promises a call to a client: it has webhooks");
        }

        foreach (var operation in Operation.All(json).Where(operation => operation.Json.ContainsKey("callbacks")))
        {
            yield return new ContractFailure(file, operation.Place, "the operation promises a call to a client: it has callbacks");
        }

        if (json["paths"] is JsonObject paths)
        {
            foreach (var (path, _) in paths.Where(pair => !pair.Key.StartsWith($"/v{major}/", StringComparison.Ordinal)))
            {
                yield return new ContractFailure(file, path, $"the path {path} does not begin with /v{major}/");
            }
        }
        else
        {
            yield return new ContractFailure(file, "paths", "no paths");
        }

        if (json["security"] is not JsonArray { Count: > 0 })
        {
            yield return new ContractFailure(file, "security", "no security declared at the top");
        }
    }

    /// <summary>R6.</summary>
    private static IEnumerable<ContractFailure> Routes(string file, JsonObject json)
    {
        var ids = Operation.All(json)
            .Where(operation => operation.OperationId is not null)
            .GroupBy(operation => operation.OperationId!)
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var operation in Operation.All(json))
        {
            if (!Operation.ContractMethods.Contains(operation.Method.ToLowerInvariant()))
            {
                yield return new ContractFailure(file, operation.Place, $"the method {operation.Method.ToLowerInvariant()}: a path has only get and post");
                continue;
            }

            foreach (var what in Route(json, operation, ids))
            {
                yield return new ContractFailure(file, operation.Place, what);
            }
        }
    }

    private static IEnumerable<string> Route(JsonObject json, Operation operation, IReadOnlyDictionary<string, List<Operation>> ids)
    {
        var op = operation.Json;
        if (operation.OperationId is not { } id)
        {
            yield return "no operationId";
        }
        else
        {
            if (!Words.IsLowerCamelCase(id))
            {
                yield return $"the operationId {id} is not a word in lowerCamelCase";
            }

            foreach (var other in ids[id].Where(other => other != operation))
            {
                yield return $"the operationId {id} is also the id of {other.Place}";
            }
        }

        if (JsonText.String(op["description"]) is not { Length: > 0 })
        {
            yield return "no description";
        }

        foreach (var what in ResponsesOf(json, op))
        {
            yield return what;
        }

        if (op["requestBody"] is { } body)
        {
            if (body["required"] is not JsonValue required || required.GetValueKind() != JsonValueKind.True)
            {
                yield return "the request body is not required";
            }

            foreach (var what in Content(json, body, "the request body", $"not {JsonMedia} alone"))
            {
                yield return what;
            }
        }

        foreach (var segment in operation.Path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!(segment.StartsWith('{') && segment.EndsWith('}')) && !Words.IsPathSegment(segment))
            {
                yield return $"the segment {segment} of the path is not in lower case with hyphens between words";
            }
        }

        var path = json["paths"]?[operation.Path]?["parameters"] as JsonArray ?? [];
        var own = op["parameters"] as JsonArray ?? [];
        foreach (var parameter in path.Concat(own).Select(parameter => Resolve(json, parameter)))
        {
            var name = JsonText.String(parameter?["name"]) ?? "(no name)";
            if (!Words.IsLowerCamelCase(name))
            {
                yield return $"the parameter name {name} is not a word in lowerCamelCase";
            }

            if (JsonText.String(parameter?["in"]) is var place && !ParameterPlaces.Contains(place))
            {
                yield return $"the parameter {name} is in {place ?? "no place"}, not in the path or the query";
            }

            if (JsonText.String(parameter?["description"]) is not { Length: > 0 })
            {
                yield return $"the parameter {name} has no description";
            }
        }

        if (op.ContainsKey("security"))
        {
            yield return "the operation has a security of its own; security is declared once, at the top";
        }
    }

    private static IEnumerable<string> ResponsesOf(JsonObject json, JsonObject op)
    {
        if (op["responses"] is not JsonObject responses)
        {
            yield return "no responses";
            yield break;
        }

        foreach (var (status, _) in responses.Where(pair => !Responses.Contains(pair.Key)))
        {
            yield return $"a response {status}: an operation has only 200 and default";
        }

        if (!responses.ContainsKey("default"))
        {
            yield return "no default response";
        }
        else if (responses["default"] is not JsonObject { Count: 1 } fallback || JsonText.String(fallback["$ref"]) != ErrorResponse)
        {
            yield return $"the default response is not a $ref to {ErrorResponse}";
        }

        if (responses["200"] is not JsonObject result)
        {
            yield return "no response 200";
            yield break;
        }

        var document = result["content"] is JsonObject { Count: 1 } content ? content[DocumentMedia] : null;
        var body = document is null
            ? Content(json, result, "the 200", $"not {JsonMedia} alone or {DocumentMedia} alone")
            : Document(document);
        foreach (var what in body)
        {
            yield return what;
        }

        var headers = result["headers"] as JsonObject ?? [];
        foreach (var header in ResultHeaders.Where(header => !headers.ContainsKey(header)))
        {
            yield return $"the 200 has no header {header}";
        }
    }

    /// <summary>The one media type application/json, whose schema is a $ref to an object schema.</summary>
    private static IEnumerable<string> Content(JsonObject json, JsonNode holder, string what, string instead)
    {
        if (holder["content"] is not JsonObject content || content.Count != 1 || !content.ContainsKey(JsonMedia))
        {
            var media = holder["content"] is JsonObject found ? string.Join(", ", found.Select(pair => pair.Key)) : "none";
            yield return $"{what} has the media types {media}, {instead}";
            yield break;
        }

        var schema = content[JsonMedia]?["schema"] as JsonObject;
        var name = ContractSchemas.NameOf(JsonText.String(schema?["$ref"]));
        if (schema is not { Count: 1 } || name is null)
        {
            yield return $"the schema of {what} is not a $ref to a schema of components/schemas";
        }
        else if (JsonText.String(json["components"]?["schemas"]?[name]?["type"]) != "object")
        {
            yield return $"the schema of {what}, {name}, is not an object schema";
        }
    }

    /// <summary>
    /// The one media type application/xml, for a document of ISO 20022: the message, whose schema is ISO's and not the
    /// description's, and the paths of the elements that the bank writes (CH8 R29).
    /// </summary>
    private static IEnumerable<string> Document(JsonNode media)
    {
        if (media["schema"] is not null)
        {
            yield return "the 200 is a document and has a schema: its schema is the one that ISO 20022 publishes";
        }

        if (JsonText.String(media[Message]) is not { } message)
        {
            yield return $"the 200 is a document with no {Message}";
        }
        else if (!Iso20022Schema.Holds(message))
        {
            yield return $"the {Message} {message}, whose schema Testing does not hold";
        }

        if (media[Elements] is not JsonArray { Count: > 0 } elements)
        {
            yield return $"the 200 is a document with no path in {Elements}";
            yield break;
        }

        var paths = elements.Select(element => JsonText.String(element) ?? JsonText.Of(element)).ToList();
        foreach (var path in paths.Where(path => !ElementPath().IsMatch(path)))
        {
            yield return $"'{path}' in {Elements} is not a row of tags with / between them";
        }

        foreach (var twice in paths.GroupBy(path => path).Where(group => group.Count() > 1))
        {
            yield return $"{twice.Key} is in {Elements} twice";
        }
    }

    private static JsonNode? Resolve(JsonObject json, JsonNode? node)
    {
        if (JsonText.String(node?["$ref"]) is { } reference && reference.StartsWith("#/", StringComparison.Ordinal))
        {
            JsonNode? target = json;
            foreach (var segment in reference[2..].Split('/'))
            {
                target = target?[segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)];
            }

            return target;
        }

        return node;
    }

    /// <summary>Every $ref in the tree, with where it is.</summary>
    private static IEnumerable<(string Place, string Reference)> References(JsonNode? node, string place)
    {
        switch (node)
        {
            case JsonObject json:
                foreach (var (key, value) in json)
                {
                    if (key == "$ref" && JsonText.String(value) is { } reference)
                    {
                        yield return (place, reference);
                    }
                    else
                    {
                        foreach (var found in References(value, $"{place}/{key}"))
                        {
                            yield return found;
                        }
                    }
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    foreach (var found in References(array[index], $"{place}/{index}"))
                    {
                        yield return found;
                    }
                }

                break;
        }
    }

    [GeneratedRegex("^[A-Za-z0-9]+(/[A-Za-z0-9]+)*$")]
    private static partial Regex ElementPath();
}
