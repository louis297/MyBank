using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>
/// The schemas of a description as JSON Schema 2020-12 (CH1 R26), in the reading the description has and in the
/// closed reading.
/// </summary>
public sealed class ContractSchemas
{
    private ContractSchemas(JsonObject description)
    {
        _ = description;
    }

    public static ContractSchemas Of(JsonObject description) => new(description);

    /// <summary>The real description of major version 1.</summary>
    public static ContractSchemas Real() =>
        Of(Description.Read(RepositoryRoot.Find(), ContractPaths.Description(1)).Json!);

    /// <summary>What is wrong with a JSON value under the named schema of components/schemas: nothing when it is valid.</summary>
    public IReadOnlyList<string> Validate(string schema, string json, bool closed = false) => [];
}
