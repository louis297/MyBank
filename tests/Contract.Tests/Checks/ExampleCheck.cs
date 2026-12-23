using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R10: the examples, where each is and what it holds.</summary>
public static partial class ExampleCheck
{
    private const string ErrorsFolder = "errors";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static IEnumerable<ContractFailure> Run(VersionFolder version)
    {
        if (!version.HasExamples || version.Description is not { Json: { } json })
        {
            return [];
        }

        return Check(version, json);
    }

    private static IEnumerable<ContractFailure> Check(VersionFolder version, JsonObject json)
    {
        var root = version.Root;
        var examples = ContractPaths.Examples(version.Major);
        var folder = Path.Combine(root, examples);
        var schemas = ContractSchemas.Of(json);
        var kinds = ErrorKinds.Of(json);
        var operations = Operation.All(json)
            .Where(operation => operation.OperationId is not null)
            .GroupBy(operation => operation.OperationId!)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            yield return new ContractFailure(ContractSet.Relative(root, file), string.Empty, $"a file that is not in a folder of {examples}");
        }

        foreach (var sub in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(sub);
            var relative = ContractSet.Relative(root, sub);
            foreach (var deeper in Directory.EnumerateDirectories(sub))
            {
                yield return new ContractFailure(ContractSet.Relative(root, deeper), string.Empty, $"a folder inside {relative}");
            }

            if (name == ErrorsFolder)
            {
                foreach (var failure in ErrorExamples(root, sub, schemas, kinds))
                {
                    yield return failure;
                }
            }
            else if (operations.TryGetValue(name, out var operation))
            {
                foreach (var failure in OperationExamples(root, sub, schemas, operation))
                {
                    yield return failure;
                }
            }
            else
            {
                yield return new ContractFailure(relative, string.Empty, $"a folder for {name}, which is the operationId of no operation of the description");
            }
        }

        foreach (var (id, operation) in operations)
        {
            var sub = Path.Combine(folder, id);
            var relative = $"{examples}/{id}";
            var files = Directory.Exists(sub) ? Directory.GetFiles(sub).Select(Path.GetFileName).ToList() : [];
            var responses = files.Where(file => file!.EndsWith(operation.ResultIsDocument ? ".response.xml" : ".response.json", StringComparison.Ordinal)).ToList();
            if (responses.Count == 0)
            {
                yield return new ContractFailure(relative, string.Empty, $"no response example of {operation.Place}");
            }
            else if (operation.ResultIsDocument)
            {
                var shown = responses.SelectMany(file => DocumentForm.Paths(File.ReadAllBytes(Path.Combine(sub, file!)))).ToHashSet();
                foreach (var path in operation.ResultElements.Where(path => !shown.Contains(path)))
                {
                    yield return new ContractFailure(relative, string.Empty, $"no example has the element {path} of x-iso20022-elements");
                }
            }

            if (operation.HasBody && !files.Any(file => file!.EndsWith(".request.json", StringComparison.Ordinal)))
            {
                yield return new ContractFailure(relative, string.Empty, $"no request example of {operation.Place}, which has a body");
            }
        }

        foreach (var (kind, statuses) in kinds)
        {
            for (var index = 0; index < statuses.Count; index++)
            {
                var name = index == 0 ? $"{kind}.json" : $"{kind}.{statuses[index]}.json";
                if (!File.Exists(Path.Combine(folder, ErrorsFolder, name)))
                {
                    yield return new ContractFailure($"{examples}/{ErrorsFolder}/{name}", string.Empty, $"the file is missing: the example of {kind} with {statuses[index]}");
                }
            }
        }
    }

    private static IEnumerable<ContractFailure> ErrorExamples(string root, string folder, ContractSchemas schemas, IReadOnlyList<ErrorKinds> kinds)
    {
        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            var relative = ContractSet.Relative(root, file);
            var match = ErrorName().Match(Path.GetFileName(file));
            if (!match.Success)
            {
                yield return new ContractFailure(relative, string.Empty, "an error example is named <kind>.json or <kind>.<status>.json");
                continue;
            }

            var kind = match.Groups["kind"].Value;
            if (kinds.FirstOrDefault(found => found.Kind == kind) is not { } known)
            {
                yield return new ContractFailure(relative, string.Empty, $"{kind} is not an error kind of x-error-kinds");
                continue;
            }

            var status = known.Statuses.Count > 0 ? known.Statuses[0] : 0;
            if (match.Groups["status"].Success)
            {
                status = int.Parse(match.Groups["status"].Value, CultureInfo.InvariantCulture);
                if (!known.Statuses.Contains(status))
                {
                    yield return new ContractFailure(relative, string.Empty, $"the kind {kind} has no status {status}");
                    continue;
                }

                if (status == known.Statuses[0])
                {
                    yield return new ContractFailure(relative, string.Empty, $"{status} is the first status of {kind}: its example is {kind}.json");
                }
            }

            if (Body(file, out var body) is { } unreadable)
            {
                yield return new ContractFailure(relative, string.Empty, unreadable);
                continue;
            }

            if (JsonText.String(body!["kind"]) != kind)
            {
                yield return new ContractFailure(relative, "kind", $"the kind is {JsonText.Of(body["kind"])}, and the file is named for {kind}");
            }

            if (JsonText.Integer(body["status"]) != status)
            {
                yield return new ContractFailure(relative, "status", $"the status is {JsonText.Of(body["status"])}, and the file is named for {status}");
            }

            foreach (var error in schemas.Validate("Error", body.ToJsonString(), closed: true))
            {
                yield return new ContractFailure(relative, string.Empty, $"not valid under Error in the closed reading: {error}");
            }
        }
    }

    private static IEnumerable<ContractFailure> OperationExamples(string root, string folder, ContractSchemas schemas, Operation operation)
    {
        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            var relative = ContractSet.Relative(root, file);
            var match = OperationName().Match(Path.GetFileName(file));
            if (!match.Success)
            {
                yield return new ContractFailure(relative, string.Empty, "an example of an operation is named <case>.request.json, <case>.response.json, or <case>.response.xml for a document");
                continue;
            }

            var @case = match.Groups["case"].Value;
            if (!Words.IsLowerCamelCase(@case))
            {
                yield return new ContractFailure(relative, string.Empty, $"the case {@case} is not a word in lowerCamelCase");
            }

            var request = match.Groups["what"].Value == "request";
            if (request && !operation.HasBody)
            {
                yield return new ContractFailure(relative, string.Empty, $"a request example of {operation.Place}, which has no request body");
                continue;
            }

            var document = match.Groups["form"].Value == "xml";
            if (!request && document != operation.ResultIsDocument)
            {
                var result = operation.ResultIsDocument ? "a document" : "JSON";
                yield return new ContractFailure(relative, string.Empty, $"a response example of {operation.Place}, whose result is {result}");
                continue;
            }

            if (document)
            {
                foreach (var fault in DocumentForm.Faults(operation, File.ReadAllBytes(file)))
                {
                    yield return new ContractFailure(relative, string.Empty, fault);
                }

                continue;
            }

            if (Body(file, out var body) is { } unreadable)
            {
                yield return new ContractFailure(relative, string.Empty, unreadable);
                continue;
            }

            var schema = request ? operation.BodySchema : operation.ResultSchema;
            if (schema is null)
            {
                continue;
            }

            foreach (var error in schemas.Validate(schema, body!.ToJsonString(), closed: true))
            {
                yield return new ContractFailure(relative, string.Empty, $"not valid under {schema} in the closed reading: {error}");
            }
        }
    }

    /// <summary>Reads an example: a JSON object in UTF-8. Gives back what is wrong, or null.</summary>
    private static string? Body(string file, out JsonObject? body)
    {
        body = null;
        string text;
        try
        {
            text = StrictUtf8.GetString(File.ReadAllBytes(file));
        }
        catch (DecoderFallbackException)
        {
            return "not text in UTF-8";
        }

        try
        {
            body = JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException error)
        {
            return $"not JSON: {error.Message}";
        }

        return body is null ? "not a JSON object" : null;
    }

    [GeneratedRegex(@"^(?<kind>[A-Za-z0-9]+)(\.(?<status>[0-9]{3}))?\.json$")]
    private static partial Regex ErrorName();

    [GeneratedRegex(@"^(?<case>[A-Za-z0-9_-]+)\.((?<what>request)\.(?<form>json)|(?<what>response)\.(?<form>json|xml))$")]
    private static partial Regex OperationName();
}
