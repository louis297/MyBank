using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>What the check for breaking changes found, and what of it fails (CH10 R37).</summary>
/// <param name="Findings">Every change from the landed description to the description that breaks a client.</param>
/// <param name="Failures">What is wrong with the pair of files, by their versions.</param>
public sealed record ChangeReport(IReadOnlyList<ContractFailure> Findings, IReadOnlyList<ContractFailure> Failures);

/// <summary>
/// CH10 R36 and R37: the check for breaking changes. It holds the description to the landed one, and judges by the keywords of
/// CH1 R7 alone. This file compares what is around the schemas, and <see cref="SchemaChange"/> the schemas.
/// </summary>
public static class ChangeCheck
{
    /// <summary>The first version whose promise holds: below it any version may break a client (ADR 0006 point 15).</summary>
    private static readonly SemanticVersion Promise = new(1, 0, 0);

    /// <summary>Checks the two descriptions of a major version. With one of them missing or unreadable there is nothing to say.</summary>
    public static ChangeReport Run(VersionFolder version)
    {
        if (version is not { Landed: { Json: { } landed } before, Description: { Json: { } described } description } ||
            SemanticVersion.TryParse(before.Version) is not { } from || SemanticVersion.TryParse(description.Version) is not { } to)
        {
            return new ChangeReport([], []);
        }

        var findings = Find(landed, described).Select(finding => new ContractFailure(description.Path, finding.Place, finding.What)).ToList();
        return new ChangeReport(findings, Judge(description.Path, from, to, findings, () => Find(described, landed)));
    }

    private static IReadOnlyList<ContractFailure> Judge(
        string path, SemanticVersion landed, SemanticVersion described, IReadOnlyList<ContractFailure> findings, Func<IReadOnlyList<(string Place, string What)>> back)
    {
        if (described < landed)
        {
            return [new ContractFailure(path, "info.version", $"the version is {described}, below the landed version {landed}")];
        }

        if (described > landed)
        {
            return landed < Promise ? [] : findings;
        }

        // Whatever the check reads and is not the same breaks a client on the way there or on the way back.
        var places = findings.Select(finding => finding.Place).Concat(back().Select(finding => finding.Place)).Distinct();
        return [.. places.Select(place => new ContractFailure(path, place, $"it is not as in {ContractPaths.LandedName}, without a new version: both have {landed}"))];
    }

    /// <summary>Every change that breaks a client: one for each difference in the table "What the check finds", with its place.</summary>
    public static IReadOnlyList<(string Place, string What)> Find(JsonObject landed, JsonObject described)
    {
        var schemas = new SchemaChange(landed, described);
        return
        [
            .. Operations(landed, described, schemas),
            .. ErrorKindsOf(landed, described),
            .. Same("components/securitySchemes", landed["components"]?["securitySchemes"], described["components"]?["securitySchemes"]),
            .. Same("security", landed["security"], described["security"]),
        ];
    }

    private static IEnumerable<(string Place, string What)> Operations(JsonObject landed, JsonObject described, SchemaChange schemas)
    {
        var after = Operation.All(described).ToDictionary(operation => operation.Place);
        foreach (var operation in Operation.All(landed))
        {
            if (!after.TryGetValue(operation.Place, out var now))
            {
                yield return (operation.Place, "the operation is gone");
                continue;
            }

            if (now.OperationId != operation.OperationId)
            {
                yield return (operation.Place, $"the operationId is {now.OperationId ?? "gone"}, and it was {operation.OperationId ?? "none"}");
            }

            foreach (var finding in Parameters(landed, described, operation, now, schemas).Concat(Body(landed, described, operation, now, schemas)).Concat(Responses(landed, described, operation, now, schemas)))
            {
                yield return finding;
            }
        }
    }

    private static IEnumerable<(string Place, string What)> Parameters(JsonObject landed, JsonObject described, Operation before, Operation now, SchemaChange schemas)
    {
        var (old, current) = (ParametersOf(landed, before), ParametersOf(described, now));
        foreach (var (key, _) in old.Where(parameter => !current.ContainsKey(parameter.Key)))
        {
            yield return ($"{before.Place}/parameters/{key.Name}", $"the parameter in {key.In} is gone");
        }

        foreach (var (key, parameter) in current)
        {
            var place = $"{before.Place}/parameters/{key.Name}";
            var known = old.GetValueOrDefault(key);
            if (IsTrue(parameter["required"]) && !IsTrue(known?["required"]))
            {
                yield return (place, known is null ? "a new parameter that a request must have" : "a parameter that a request must now have");
            }

            if (known is not null)
            {
                foreach (var finding in schemas.InRequest($"{place}/schema", known["schema"], parameter["schema"]))
                {
                    yield return finding;
                }
            }
        }
    }

    private static IEnumerable<(string Place, string What)> Body(JsonObject landed, JsonObject described, Operation before, Operation now, SchemaChange schemas)
    {
        var place = $"{before.Place}/requestBody";
        var (old, current) = (Reference.Follow(landed, before.Json["requestBody"]), Reference.Follow(described, now.Json["requestBody"]));
        if (IsTrue(current?["required"]) && !IsTrue(old?["required"]))
        {
            yield return (place, "a request must now have a body");
        }

        foreach (var finding in Content(place, old, current, schemas.InRequest))
        {
            yield return finding;
        }
    }

    private static IEnumerable<(string Place, string What)> Responses(JsonObject landed, JsonObject described, Operation before, Operation now, SchemaChange schemas)
    {
        var current = now.Json["responses"] as JsonObject ?? [];
        foreach (var (status, response) in before.Json["responses"] as JsonObject ?? [])
        {
            var place = $"{before.Place}/responses/{status}";
            if (!current.ContainsKey(status))
            {
                yield return (place, "the response is gone");
                continue;
            }

            var (old, after) = (Reference.Follow(landed, response), Reference.Follow(described, current[status]));
            foreach (var header in Gone(old?["headers"], after?["headers"]))
            {
                yield return ($"{place}/headers/{header}", "the header is gone");
            }

            foreach (var finding in Content(place, old, after, schemas.InResponse))
            {
                yield return finding;
            }
        }
    }

    /// <summary>The media types of a body, and the schema of each that both have.</summary>
    private static IEnumerable<(string Place, string What)> Content(
        string place, JsonNode? old, JsonNode? current, Func<string, JsonNode?, JsonNode?, IEnumerable<(string Place, string What)>> schema)
    {
        foreach (var media in Gone(old?["content"], current?["content"]))
        {
            yield return ($"{place}/content/{media}", "the media type is gone");
        }

        foreach (var (media, value) in old?["content"] as JsonObject ?? [])
        {
            if (current?["content"]?[media] is { } now)
            {
                foreach (var finding in schema($"{place}/content/{media}/schema", value?["schema"], now["schema"]))
                {
                    yield return finding;
                }
            }
        }
    }

    private static IEnumerable<(string Place, string What)> ErrorKindsOf(JsonObject landed, JsonObject described)
    {
        var current = ErrorKinds.Of(described).ToDictionary(kind => kind.Kind, kind => kind.Statuses);
        foreach (var (kind, statuses) in ErrorKinds.Of(landed))
        {
            var place = $"x-error-kinds/{kind}";
            if (!current.TryGetValue(kind, out var now))
            {
                yield return (place, "the error kind is gone");
            }
            else if (statuses.Except(now).ToList() is { Count: > 0 } gone)
            {
                yield return (place, $"the status {string.Join(", ", gone)} is gone");
            }
            else if (statuses.Count > 0 && now[0] != statuses[0])
            {
                yield return (place, $"the first status is {now[0]}, and it was {statuses[0]}");
            }
        }
    }

    /// <summary>How a credential is presented: it is the same, but for what is said of it to a person.</summary>
    private static IEnumerable<(string Place, string What)> Same(string place, JsonNode? landed, JsonNode? described)
    {
        if (!JsonNode.DeepEquals(WithoutDescriptions(landed), WithoutDescriptions(described)))
        {
            yield return (place, $"another way to present a credential: {JsonText.Of(WithoutDescriptions(described))}, and it was {JsonText.Of(WithoutDescriptions(landed))}");
        }
    }

    private static JsonNode? WithoutDescriptions(JsonNode? node) => node switch
    {
        JsonObject json => new JsonObject(json.Where(pair => pair.Key != "description").Select(pair => KeyValuePair.Create(pair.Key, WithoutDescriptions(pair.Value)))),
        JsonArray array => new JsonArray([.. array.Select(WithoutDescriptions)]),
        _ => node?.DeepClone(),
    };

    /// <summary>The parameters of an operation, its own and those of its path, by their name and where they are.</summary>
    private static Dictionary<(string Name, string In), JsonObject> ParametersOf(JsonObject description, Operation operation)
    {
        var found = new Dictionary<(string, string), JsonObject>();
        var ofPath = description["paths"]?[operation.Path]?["parameters"] as JsonArray ?? [];
        foreach (var node in ofPath.Concat(operation.Json["parameters"] as JsonArray ?? []))
        {
            if (Reference.Follow(description, node) is JsonObject parameter)
            {
                found[(JsonText.String(parameter["name"]) ?? string.Empty, JsonText.String(parameter["in"]) ?? string.Empty)] = parameter;
            }
        }

        return found;
    }

    private static IEnumerable<string> Gone(JsonNode? old, JsonNode? current) =>
        (old as JsonObject ?? []).Select(pair => pair.Key).Where(key => current is not JsonObject now || !now.ContainsKey(key));

    private static bool IsTrue(JsonNode? node) => node is JsonValue value && value.GetValueKind() == System.Text.Json.JsonValueKind.True;
}
