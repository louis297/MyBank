using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>LG1 R16, R17: reads a response of Fineract as an answer, a refusal or a failure.</summary>
public static class ResponseReader
{
    private const string CodeProperty = "userMessageGlobalisationCode";
    private const string MessageProperty = "defaultUserMessage";

    /// <summary>
    /// Reads one response, in the order of LG1 R16: a status from 200 to 299 is an answer; 401 is a refused
    /// credential; any other status with a JSON object that holds a text error code is a refusal; anything else is
    /// unexpected. <paramref name="holdsPassword"/> marks a request whose body holds a password: its refusal keeps
    /// error codes and parameter names only.
    /// </summary>
    public static FineractResult Read(string method, string path, int status, byte[] body, bool holdsPassword)
    {
        if (status is >= 200 and <= 299)
        {
            return new Answer(ParseAnswer(method, path, status, body));
        }

        if (status == 401)
        {
            throw new FineractFailure(FailureKind.CredentialRefused, method, path, status);
        }

        return ReadRefusal(status, body, holdsPassword)
            ?? throw new FineractFailure(FailureKind.Unexpected, method, path, status);
    }

    private static JsonElement ParseAnswer(string method, string path, int status, byte[] body)
    {
        if (body.Length == 0)
        {
            return JsonDocument.Parse("null").RootElement.Clone();
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new FineractFailure(FailureKind.Unexpected, method, path, status);
        }
    }

    private static Refusal? ReadRefusal(int status, byte[] body, bool holdsPassword)
    {
        if (status is < 400 or > 499 || body.Length == 0)
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, CodeProperty) is not { } code)
            {
                return null;
            }

            var entries = new List<RefusalEntry>();
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
            {
                // Only the error code, the parameter and the message are taken: args repeat what was sent.
                entries.AddRange(
                    from error in errors.EnumerateArray()
                    where error.ValueKind == JsonValueKind.Object && Text(error, CodeProperty) is not null
                    select new RefusalEntry(
                        Text(error, CodeProperty)!,
                        Text(error, "parameterName"),
                        holdsPassword ? null : Text(error, MessageProperty)));
            }

            return new Refusal(status, code, entries, holdsPassword ? null : Text(root, MessageProperty));
        }
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
