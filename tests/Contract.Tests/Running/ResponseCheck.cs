using System.Text.Json;
using System.Text.Json.Nodes;
using MyBank.Channels;

namespace MyBank.Contract.Tests;

/// <summary>
/// The one check that every response of bank-api passes through before a contract test looks at it (CH1 R27). It
/// reads the response by the description alone. The body of a result is valid, in the closed reading, under the schema
/// that the description gives for the 200 of the operation that was called (CH3 R33). A result that is a document is held
/// to the form of one, to ISO's schema of its message, and to the paths that the description lists (CH8 R31).
/// </summary>
public sealed class ResponseCheck
{
    private const string ResultMediaType = "application/json";
    private const string DocumentMediaType = "application/xml";
    private const string ErrorMediaType = "application/problem+json";

    private readonly string? _landed;
    private readonly ContractSchemas _schemas;
    private readonly IReadOnlyList<ErrorKinds> _kinds;
    private readonly IReadOnlyList<Operation> _operations;

    private ResponseCheck(string? landed, JsonObject description)
    {
        _landed = landed;
        _schemas = ContractSchemas.Of(description);
        _kinds = ErrorKinds.Of(description);
        _operations = [.. Operation.All(description)];
    }

    /// <summary>The check by the real files: the landed version of R2, and the description of major version 1.</summary>
    public static ResponseCheck Real()
    {
        var root = RepositoryRoot.Find();
        return new ResponseCheck(VersionTable.Landed(root, 1), Description.Read(root, ContractPaths.Description(1)).Json!);
    }

    /// <summary>
    /// Everything wrong with a response. Reads its body to the end. The operation is the operationId of the one that the
    /// request was for, or null when it was for none.
    /// </summary>
    public async Task<IReadOnlyList<string>> Check(HttpResponseMessage response, string? operation)
    {
        var failures = new List<string>();
        var status = (int)response.StatusCode;
        if (status != 200 && status is < 400 or > 599)
        {
            failures.Add($"the status {status}: a response has 200 or a status from 400 to 599");
        }

        var versions = response.Headers.TryGetValues(ContractVersion.Header, out var found) ? found.ToList() : [];
        if (versions.Count == 0)
        {
            failures.Add($"no header {ContractVersion.Header}");
        }
        else if (_landed is null || SemanticVersion.TryParse(_landed) is null)
        {
            failures.Add($"{ContractVersion.Header} is {string.Join(", ", versions)}, and the table of versions has no landed version");
        }
        else if (versions.Count != 1 || versions[0] != _landed)
        {
            failures.Add($"{ContractVersion.Header} is {string.Join(", ", versions)}, and the landed version is {_landed}");
        }

        var cache = response.Headers.TryGetValues("Cache-Control", out var caches) ? string.Join(", ", caches) : null;
        if (cache != "no-store")
        {
            failures.Add($"Cache-Control is {cache ?? "missing"}, not no-store");
        }

        var media = response.Content.Headers.ContentType?.MediaType;
        if (status == 200)
        {
            failures.AddRange(await Result(response.Content, operation, media));
        }
        else if (status is >= 400 and <= 599)
        {
            failures.AddRange(Error(response, status, media, await response.Content.ReadAsStringAsync()));
        }

        return failures;
    }

    private async Task<IEnumerable<string>> Result(HttpContent content, string? operation, string? media)
    {
        var called = operation is null ? null : _operations.FirstOrDefault(known => known.OperationId == operation);
        var failures = new List<string>();
        var expected = called?.ResultIsDocument == true ? DocumentMediaType : ResultMediaType;
        if (media != expected)
        {
            failures.Add($"a result as {media ?? "no media type"}, not {expected}");
        }

        if (called?.ResultIsDocument == true)
        {
            failures.AddRange(DocumentForm.Faults(called, await content.ReadAsByteArrayAsync()).Select(fault => $"the body: {fault}"));
        }
        else if (called?.ResultSchema is { } schema)
        {
            var body = await content.ReadAsStringAsync();
            failures.AddRange(_schemas.Validate(schema, body.Length == 0 ? "null" : body, closed: true)
                .Select(error => $"the body is not valid under {schema} in the closed reading: {error}"));
        }
        else
        {
            failures.Add($"a result of {operation ?? "no operation"}, and the description has no operation with a result of that name");
        }

        return failures;
    }

    private IEnumerable<string> Error(HttpResponseMessage response, int status, string? media, string body)
    {
        if (media != ErrorMediaType)
        {
            yield return $"an error as {media ?? "no media type"}, not {ErrorMediaType}";
        }

        foreach (var error in _schemas.Validate("Error", body.Length == 0 ? "null" : body, closed: true))
        {
            yield return $"the body is not valid under Error in the closed reading: {error}";
        }

        JsonObject? json = null;
        try
        {
            json = JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
        }

        if (json is not null)
        {
            if (JsonText.Integer(json["status"]) is { } written && written != status)
            {
                yield return $"the body's status is {written}, and the response's is {status}";
            }

            if (JsonText.String(json["kind"]) is { } kind &&
                _kinds.FirstOrDefault(known => known.Kind == kind) is { } statuses && !statuses.Statuses.Contains(status))
            {
                yield return $"the kind {kind} with the status {status}, which x-error-kinds does not give it";
            }
        }

        if (status == 401 && response.Headers.WwwAuthenticate.Count == 0)
        {
            yield return "a 401 with no WWW-Authenticate header";
        }

        if (status == 405 && response.Content.Headers.Allow.Count == 0)
        {
            yield return "a 405 with no Allow header";
        }
    }
}
