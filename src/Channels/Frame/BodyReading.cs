using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;

namespace MyBank.Channels.Frame;

/// <summary>
/// How the frame reads the body of a POST (CH4 R9): one JSON object in UTF-8, of at most 65,536 bytes, sent as
/// application/json, held against the fields that the route names. What the strings hold is the route's to judge.
/// </summary>
internal static class BodyReading
{
    public const int MaxBytes = 65_536;

    /// <summary>The strings of the body by their paths; or none, and the status of the refusal, with a detail for a 400.</summary>
    public sealed record Reading(IReadOnlyDictionary<string, string>? Strings, int Status = StatusCodes.Status200OK, string? Problem = null);

    /// <summary>For a route that has no body, whose request's body is not read.</summary>
    public static readonly Reading None = new(new Dictionary<string, string>());

    public static async Task<Reading> Read(HttpRequest request, IReadOnlyList<BodyField> named, CancellationToken cancellationToken)
    {
        if (!IsJson(request.ContentType))
        {
            return new Reading(null, StatusCodes.Status415UnsupportedMediaType);
        }

        if (request.ContentLength > MaxBytes)
        {
            return new Reading(null, StatusCodes.Status413PayloadTooLarge);
        }

        // One byte more than a body may have: to read it is to know that there are too many.
        var buffer = new byte[MaxBytes + 1];
        int length;
        try
        {
            length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        }
        catch (BadHttpRequestException)
        {
            // Chunks that are not well formed, or a body that breaks off or comes too slowly.
            return Refused("The body cannot be read to its end.");
        }

        if (length > MaxBytes)
        {
            return new Reading(null, StatusCodes.Status413PayloadTooLarge);
        }

        return Parsed(buffer.AsMemory(0, length), named);
    }

    private static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var type)
        && string.Equals(type.MediaType, "application/json", StringComparison.OrdinalIgnoreCase)
        && (type.CharSet is null || string.Equals(type.CharSet.Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase));

    private static Reading Parsed(ReadOnlyMemory<byte> body, IReadOnlyList<BodyField> named)
    {
        if (!Utf8.IsValid(body.Span))
        {
            return Refused("The body is not UTF-8.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return Refused("The body is not one JSON object.");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Refused("The body is not one JSON object.");
            }

            var strings = new Dictionary<string, string>(StringComparer.Ordinal);
            return ProblemOf(document.RootElement, named, string.Empty, strings) is { } problem ? Refused(problem) : new Reading(strings);
        }
    }

    /// <summary>
    /// Holds an object against its fields, and keeps its strings by their paths. Gives back what is wrong with the first
    /// field that is not as the route names it, or null.
    /// </summary>
    private static string? ProblemOf(JsonElement value, IReadOnlyList<BodyField> named, string within, Dictionary<string, string> strings)
    {
        var there = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in value.EnumerateObject())
        {
            if (!TryText(() => member.Name, out var name))
            {
                return $"The name of a field{(within.Length == 0 ? string.Empty : $" of '{within.TrimEnd('.')}'")} is not text.";
            }

            var path = within + name;
            var field = named.FirstOrDefault(field => field.Name == name);
            if (field is null)
            {
                return $"The route has no field {QueryReading.Shown(path)}.";
            }

            if (!there.Add(name))
            {
                return $"The field '{path}' is there twice.";
            }

            if (field.Fields is { } fields)
            {
                if (member.Value.ValueKind != JsonValueKind.Object)
                {
                    return $"The field '{path}' is an object.";
                }

                if (ProblemOf(member.Value, fields, path + ".", strings) is { } inside)
                {
                    return inside;
                }
            }
            else if (member.Value.ValueKind != JsonValueKind.String)
            {
                return $"The field '{path}' is a string.";
            }
            else if (!TryText(member.Value.GetString, out var text))
            {
                return $"The field '{path}' is not text.";
            }
            else
            {
                strings.Add(path, text);
            }
        }

        return named.FirstOrDefault(field => field.Required && !there.Contains(field.Name)) is { } missing
            ? $"The field '{within}{missing.Name}' must be there."
            : null;
    }

    /// <summary>Reads a string of the document. An escape such as \ud800 with no second half is JSON, and is no text.</summary>
    private static bool TryText(Func<string?> read, [NotNullWhen(true)] out string? text)
    {
        try
        {
            text = read();
        }
        catch (InvalidOperationException)
        {
            text = null;
        }

        return text is not null;
    }

    private static Reading Refused(string problem) => new(null, StatusCodes.Status400BadRequest, problem);
}
