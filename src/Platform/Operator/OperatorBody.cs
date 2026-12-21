using System.Net.Http.Headers;
using System.Text.Json;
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
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await request.Body.ReadAsync(buffer.AsMemory(length), cancellationToken);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        if (length > MaxBytes)
        {
            return Refused($"The body is larger than {MaxBytes} bytes.");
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

    private static bool IsOfType(JsonElement value, OperatorFieldType type) => type switch
    {
        OperatorFieldType.String => value.ValueKind == JsonValueKind.String,
        OperatorFieldType.WholeNumber => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        OperatorFieldType.TrueOrFalse => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        _ => value.ValueKind == JsonValueKind.Object,
    };

    private static string Described(OperatorFieldType type) => type switch
    {
        OperatorFieldType.String => "a string",
        OperatorFieldType.WholeNumber => "a whole number",
        OperatorFieldType.TrueOrFalse => "true or false",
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
        catch (JsonException)
        {
        }

        return string.Empty;
    }
}
