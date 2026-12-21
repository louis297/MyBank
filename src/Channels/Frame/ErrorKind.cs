namespace MyBank.Channels.Frame;

/// <summary>An error kind of the outward contract that the bank writes, with its fixed title (CH1 R18).</summary>
internal sealed record ErrorKind(string Name, string Title)
{
    public static readonly ErrorKind Unauthenticated = new("unauthenticated", "No credential that the bank accepts.");

    public static readonly ErrorKind UnknownRoute = new("unknownRoute", "No such route in the contract.");

    public static readonly ErrorKind InternalError = new("internalError", "A fault in the bank.");
}
