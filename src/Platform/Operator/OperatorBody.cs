using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;

namespace MyBank.Platform.Operator;

/// <summary>
/// How the frame reads the body of a POST (CH2 R58): one JSON object in UTF-8, of at most 65,536 bytes, sent as
/// application/json, held against the fields that the route names. What is wrong is said in a detail.
/// </summary>
internal static class OperatorBody
{
    public const int MaxBytes = 65_536;

    public sealed record Reading(IReadOnlyDictionary<string, JsonElement>? Fields, string? Problem);

    public static async Task<Reading> Read(HttpRequest request, IReadOnlyList<OperatorField> named, CancellationToken cancellationToken)
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType) ||
            !string.Equals(mediaType.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            return Refused("The body is sent as application/json.");
        }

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
            return Refused($"The body is larger than {MaxBytes} bytes.");
        }

        if (!Utf8.IsValid(buffer.AsSpan(0, length)))
        {
            return Refused("The body is not UTF-8.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(buffer.AsMemory(0, length), new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException error) when (error.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
        {
            return Refused($"A field is there twice{Twice(buffer.AsSpan(0, length))}.");
        }
        catch (JsonException)
        {
            return Refused("The body is no JSON object.");
        }
        catch (InvalidOperationException)
        {
            // The names are compared, so each is read: an escape such as \ud800 with no second half is JSON, and is no text.
            return Refused("The name of a field is not text.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Refused("The body is no JSON object.");
            }

            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var member in root.EnumerateObject())
            {
                var field = named.FirstOrDefault(field => field.Name == member.Name);
                if (field is null)
                {
                    return Refused($"The field '{member.Name}' is not a field of this route.");
                }

                if (member.Value.ValueKind == JsonValueKind.Null)
                {
                    return Refused($"The field '{member.Name}' is null.");
                }

                if (!IsOfType(member.Value, field.Type))
                {
                    return Refused($"The field '{member.Name}' is {Described(field.Type)}.");
                }

                if (field.Type == OperatorFieldType.String && !IsText(member.Value))
                {
                    return Refused($"The field '{member.Name}' is not text.");
                }

                fields[member.Name] = member.Value.Clone();
            }

            if (named.FirstOrDefault(field => field.Required && !fields.ContainsKey(field.Name)) is { } missing)
            {
                return Refused($"The field '{missing.Name}' must be there.");
            }

            return new Reading(fields, null);
        }
    }

    private static Reading Refused(string problem) => new(null, problem);

    /// <summary>Whether a string of the document is text. Half of a surrogate pair, as an escape, is JSON and is not.</summary>
    private static bool IsText(JsonElement value)
    {
        try
        {
            return value.GetString() is not null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool IsOfType(JsonElement value, OperatorFieldType type) => type switch
    {
        OperatorFieldType.String => value.ValueKind == JsonValueKind.String,
        OperatorFieldType.WholeNumber => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        OperatorFieldType.TrueOrFalse => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        OperatorFieldType.List => value.ValueKind == JsonValueKind.Array,
        _ => value.ValueKind == JsonValueKind.Object,
    };

    private static string Described(OperatorFieldType type) => type switch
    {
        OperatorFieldType.String => "a string",
        OperatorFieldType.WholeNumber => "a whole number",
        OperatorFieldType.TrueOrFalse => "true or false",
        OperatorFieldType.List => "a list",
        _ => "an object",
    };

    /// <summary>The name of the first field of the object that is there twice, as ": 'name'", or nothing.</summary>
    private static string Twice(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1)
                {
                    var name = reader.GetString()!;
                    if (!seen.Add(name))
                    {
                        return $": '{name}'";
                    }
                }
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // What comes after the fault cannot be read, or is a name that is not text.
        }

        return string.Empty;
    }
}
