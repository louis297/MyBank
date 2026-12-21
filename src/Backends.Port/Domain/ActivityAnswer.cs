namespace MyBank.Backends.Port.Domain;

/// <summary>
/// The answer to a read of activity (CH2 R25): a page; the backend has no such account; or the backend gave no
/// answer that can be used now.
/// </summary>
public abstract record ActivityAnswer
{
    private ActivityAnswer()
    {
    }

    /// <summary>A page of the account's activity.</summary>
    public sealed record Found(ActivityPage Page) : ActivityAnswer;

    /// <summary>The backend has no such account.</summary>
    public sealed record UnknownAccount : ActivityAnswer;

    /// <summary>The backend gave no answer that can be used now. The same question may be answered later.</summary>
    public sealed record Unreachable(string Reason) : ActivityAnswer;
}
