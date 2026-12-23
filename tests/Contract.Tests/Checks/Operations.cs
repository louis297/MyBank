using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>An operation of the description: its method in capitals, its path, and its JSON.</summary>
public sealed record Operation(string Method, string Path, JsonObject Json)
{
    /// <summary>The methods of HTTP that OpenAPI writes as the keys of a path item.</summary>
    public static readonly string[] HttpMethods = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    /// <summary>The methods the contract uses (ADR 0006 point 27).</summary>
    public static readonly string[] ContractMethods = ["get", "post"];

    /// <summary>How a failure names the operation: GET /v1/things.</summary>
    public string Place => $"{Method} {Path}";

    public string? OperationId => JsonText.String(Json["operationId"]);

    /// <summary>The schema name of the 200 body, or null when it is not a $ref into components/schemas.</summary>
    public string? ResultSchema => ContractSchemas.NameOf(JsonText.String(Json["responses"]?["200"]?["content"]?["application/json"]?["schema"]?["$ref"]));

    /// <summary>Whether the 200 body is a document of ISO 20022, and not JSON (CH8 R29).</summary>
    public bool ResultIsDocument => ResultDocument is not null;

    /// <summary>The message that the 200 body is a document of, such as camt.053.001.08.</summary>
    public string? ResultMessage => JsonText.String(ResultDocument?["x-iso20022-message"]);

    /// <summary>The paths of the elements that such a document may have, below Document/BkToCstmrStmt.</summary>
    public IReadOnlyList<string> ResultElements =>
        ResultDocument?["x-iso20022-elements"] is JsonArray elements ? [.. elements.Select(JsonText.String).OfType<string>()] : [];

    private JsonNode? ResultDocument => Json["responses"]?["200"]?["content"]?["application/xml"];

    /// <summary>The schema name of the request body, or null when there is none or it is not a $ref into components/schemas.</summary>
    public string? BodySchema => ContractSchemas.NameOf(JsonText.String(Json["requestBody"]?["content"]?["application/json"]?["schema"]?["$ref"]));

    public bool HasBody => Json.ContainsKey("requestBody");

    /// <summary>Every operation of a description, of any method, in the order it is written.</summary>
    public static IEnumerable<Operation> All(JsonObject description)
    {
        if (description["paths"] is not JsonObject paths)
        {
            yield break;
        }

        foreach (var (path, item) in paths)
        {
            if (item is not JsonObject methods)
            {
                continue;
            }

            foreach (var (key, operation) in methods)
            {
                if (HttpMethods.Contains(key) && operation is JsonObject json)
                {
                    yield return new Operation(key.ToUpperInvariant(), path, json);
                }
            }
        }
    }
}
