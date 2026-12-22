namespace MyBank.Channels.Frame;

/// <summary>
/// A field of a route's body (CH4 R9): its name, whether it must be there, and the fields it has of its own when it is an
/// object. With none it is a string.
/// </summary>
public sealed record BodyField(string Name, bool Required, IReadOnlyList<BodyField>? Fields = null)
{
    public static BodyField Text(string name) => new(name, Required: true);

    public static BodyField OptionalText(string name) => new(name, Required: false);

    public static BodyField Object(string name, params BodyField[] fields) => new(name, Required: true, fields);
}
