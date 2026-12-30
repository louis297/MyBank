namespace MyBank.Migration.Extract;

/// <summary>MG4 R24: one JSON object, on one line. It writes nothing yet.</summary>
internal sealed class JsonLine
{
    private readonly string _text = string.Empty;

    public JsonLine Text(string name, string? value) => this;

    public override string ToString() => _text;
}
