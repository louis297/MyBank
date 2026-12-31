using System.Globalization;
using System.Text;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R24: one JSON object, written with no space between its parts, its members in the order in which they are given. A
/// character is escaped only where JSON asks for it. <c>System.Text.Json</c> escapes more, whichever encoder it is given.
/// </summary>
internal sealed class JsonLine
{
    private readonly StringBuilder _text = new("{");

    public JsonLine Text(string name, string? value)
    {
        Name(name);
        if (value is null)
        {
            _text.Append("null");
        }
        else
        {
            Quoted(value);
        }

        return this;
    }

    /// <summary>An amount, as a JSON string with the digits that Fineract gave (R23).</summary>
    public JsonLine Amount(string name, Amount? value) => Text(name, value?.Text);

    public JsonLine Flag(string name, bool? value) => Raw(name, value switch { true => "true", false => "false", null => "null" });

    public JsonLine Whole(string name, long value) => Raw(name, value.ToString(CultureInfo.InvariantCulture));

    public JsonLine Object(string name, JsonLine? value) => Raw(name, value?.ToString() ?? "null");

    public JsonLine Array(string name, IEnumerable<JsonLine> values) => Raw(name, $"[{string.Join(',', values)}]");

    public override string ToString() => $"{_text}}}";

    private JsonLine Raw(string name, string value)
    {
        Name(name);
        _text.Append(value);
        return this;
    }

    private void Name(string name)
    {
        if (_text.Length > 1)
        {
            _text.Append(',');
        }

        Quoted(name);
        _text.Append(':');
    }

    private void Quoted(string value)
    {
        _text.Append('"');
        foreach (var c in value)
        {
            _ = c switch
            {
                '"' => _text.Append("\\\""),
                '\\' => _text.Append("\\\\"),
                '\n' => _text.Append("\\n"),
                '\r' => _text.Append("\\r"),
                '\t' => _text.Append("\\t"),
                < ' ' => _text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)),
                _ => _text.Append(c),
            };
        }

        _text.Append('"');
    }
}
