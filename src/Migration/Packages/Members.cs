using System.Globalization;
using System.Text.Json;
using MyBank.Migration.Domain;

namespace MyBank.Migration.Packages;

/// <summary>
/// One JSON object of a package, whose members are read one after the other, in the order of their table: each has to be there, and no other (MG5 R6). A
/// member that is not as the form says is a refusal that names it, and never writes what it holds.
/// </summary>
internal sealed class Members
{
    private const int Sha256Digits = 64;

    private readonly Place _at;

    /// <summary>What stands before the name of a member in a refusal, such as <c>taxData.</c>.</summary>
    private readonly string _within;

    private readonly IReadOnlyList<JsonProperty> _members;
    private int _next;
    private string _last;

    private Members(Place at, string name, JsonElement value) =>
        (_at, _within, _members, _last) = (at, name.Length == 0 ? name : $"{name}.", [.. value.EnumerateObject()], name);

    /// <summary>Reads a line that is one JSON object.</summary>
    public static T OfLine<T>(TextLine line, Func<Members, T> read)
    {
        JsonElement value;
        try
        {
            value = JsonElement.Parse(line.Text);
        }
        catch (JsonException)
        {
            throw line.At.Refused("it is not one JSON object.");
        }

        return value.ValueKind == JsonValueKind.Object ? ReadWhole(new Members(line.At, string.Empty, value), read) : throw line.At.Refused("it is not one JSON object.");
    }

    public string Text(string name) => TextOrNull(name) ?? throw Refused(name, "it is null, and has to be a text.");

    public string? TextOrNull(string name)
    {
        var value = Next(name);
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => Decoded(name, value),
            _ => throw Refused(name, "it is no text."),
        };
    }

    /// <summary>A text that is one of a few words.</summary>
    public string Word(string name, params ReadOnlySpan<string> words)
    {
        var text = Text(name);
        return words.Contains(text) ? text : throw Refused(name, $"it is none of {string.Join(", ", words)}.");
    }

    public string Sha256(string name)
    {
        var text = Text(name);
        return text.Length == Sha256Digits && text.All(char.IsAsciiHexDigitLower) ? text : throw Refused(name, $"it is not {Sha256Digits} hexadecimal digits in lower case.");
    }

    public DateOnly Day(string name) =>
        DateOnly.TryParseExact(Text(name), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : throw Refused(name, "it is no date as yyyy-MM-dd.");

    public decimal Amount(string name) => AmountOrNull(name) ?? throw Refused(name, "it is null, and has to be an amount.");

    public decimal? AmountOrNull(string name) =>
        TextOrNull(name) is not { } text ? null : PlainAmount.TryRead(text, out var amount) ? amount : throw Refused(name, "it is no amount in the form of a package.");

    /// <summary>An amount of a control total: the digits of the control report, which may end with zeros (MG9 R22).</summary>
    public decimal ReportedAmount(string name)
    {
        var text = Text(name);
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            && amount.ToString(CultureInfo.InvariantCulture) == text
                ? amount
                : throw Refused(name, "it is no amount in the form of a control report.");
    }

    public bool Flag(string name) => Next(name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Refused(name, "it is neither true nor false."),
    };

    /// <summary>A whole number from zero up, written as a JSON number.</summary>
    public int Count(string name) =>
        Next(name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var count) && count >= 0 ? count : throw Refused(name, "it is no whole number from 0 up.");

    public T Object<T>(string name, Func<Members, T> read) where T : class => ObjectOrNull(name, read) ?? throw Refused(name, "it is null, and has to be an object.");

    public T? ObjectOrNull<T>(string name, Func<Members, T> read) where T : class
    {
        var value = Next(name);
        return value.ValueKind == JsonValueKind.Null ? null : Inside(name, value, read);
    }

    public IReadOnlyList<T> Array<T>(string name, Func<Members, T> read)
    {
        var value = Next(name);
        return value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Select((element, index) => Inside($"{name}[{index.ToString(CultureInfo.InvariantCulture)}]", element, read))]
            : throw Refused(name, "it is no array.");
    }

    /// <summary>An array in which no two objects have one key.</summary>
    public IReadOnlyList<T> Array<T>(string name, Func<Members, T> read, Func<T, string> keyOf)
    {
        var (objects, keys) = (Array(name, read), new HashSet<string>(StringComparer.Ordinal));
        for (var index = 0; index < objects.Count; index++)
        {
            if (!keys.Add(keyOf(objects[index])))
            {
                throw Refused($"{name}[{index.ToString(CultureInfo.InvariantCulture)}]", "an object before it is of the same.");
            }
        }

        return objects;
    }

    /// <summary>The refusal of a member of this object.</summary>
    public PackageRefused Refused(string name, string why) => _at.Refused(_within + name, why);

    private T Inside<T>(string name, JsonElement value, Func<Members, T> read) =>
        value.ValueKind == JsonValueKind.Object ? ReadWhole(new Members(_at, _within + name, value), read) : throw Refused(name, "it is no object.");

    private static T ReadWhole<T>(Members members, Func<Members, T> read)
    {
        var result = read(members);
        return members._next == members._members.Count ? result : throw members.Refused(members._last, "a member follows it that the form does not have.");
    }

    private JsonElement Next(string name)
    {
        if (_next == _members.Count || !IsNamed(_members[_next], name))
        {
            throw Refused(name, "it is not there, or not in its place.");
        }

        _last = name;
        return _members[_next++].Value;
    }

    private static bool IsNamed(JsonProperty member, string name)
    {
        try
        {
            return member.NameEquals(name);
        }
        catch (InvalidOperationException)
        {
            // The name holds half of a character, written as an escape.
            return false;
        }
    }

    private string Decoded(string name, JsonElement value)
    {
        try
        {
            return value.GetString()!;
        }
        catch (InvalidOperationException)
        {
            throw Refused(name, "it holds half of a character.");
        }
    }
}
