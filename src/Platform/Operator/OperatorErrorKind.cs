namespace MyBank.Platform.Operator;

/// <summary>An error kind that every operator route shares, with its status and its fixed title (CH2 R53, ADR 0007 point 25).</summary>
public sealed record OperatorErrorKind(string Name, int Status, string Title)
{
    public static readonly OperatorErrorKind InvalidRequest = new("invalidRequest", 400, "The request is not one that this route takes.");

    public static readonly OperatorErrorKind Unauthenticated = new("unauthenticated", 401, "The request has no operator credential that the bank accepts.");

    public static readonly OperatorErrorKind UnknownRoute = new("unknownRoute", 404, "No operator route has this path and method.");

    public static readonly OperatorErrorKind MethodNotAllowed = new("unknownRoute", 405, "No operator route has this path and method.");

    public static readonly OperatorErrorKind RequestIdReused = new("requestIdReused", 409, "The request id was used before, with other content.");

    public static readonly OperatorErrorKind InternalError = new("internalError", 500, "A fault in the bank.");

    public static readonly OperatorErrorKind Unavailable = new("unavailable", 503, "The bank cannot answer this now. Try again later.");
}
