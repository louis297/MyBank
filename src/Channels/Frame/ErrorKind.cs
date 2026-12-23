namespace MyBank.Channels.Frame;

/// <summary>An error kind of the outward contract that the bank writes, with its status (CH1 R9) and its fixed title (R18).</summary>
public sealed record ErrorKind
{
    public static readonly ErrorKind InvalidRequest = new("invalidRequest", 400, "The request is not one that the contract allows.");

    public static readonly ErrorKind UnknownCursor = new("unknownCursor", 400, "The bank cannot use this cursor.");

    public static readonly ErrorKind Unauthenticated = new("unauthenticated", 401, "No credential that the bank accepts.");

    public static readonly ErrorKind UnknownAccount = new("unknownAccount", 404, "No such account for this credential.");

    public static readonly ErrorKind UnknownStatement = new("unknownStatement", 404, "The account has no statement of this date.");

    public static readonly ErrorKind UnknownRoute = new("unknownRoute", 404, "No such route in the contract.");

    public static readonly ErrorKind InstructionIdReused = new("instructionIdReused", 409, "The instruction id was used before, with other content.");

    public static readonly ErrorKind InternalError = new("internalError", 500, "A fault in the bank.");

    public static readonly ErrorKind FeedStopped = new("feedStopped", 503, "The bank cannot answer for this account now.");

    public static readonly ErrorKind StatementNotReady = new("statementNotReady", 503, "The statement of this date is not made yet.");

    public static readonly ErrorKind Unavailable = new("unavailable", 503, "The bank cannot answer now.");

    private ErrorKind(string name, int status, string title)
    {
        Name = name;
        Status = status;
        Title = title;
    }

    public string Name { get; }

    /// <summary>The kind's status. The frame alone writes unknownRoute with 405 as well.</summary>
    public int Status { get; }

    public string Title { get; }
}
