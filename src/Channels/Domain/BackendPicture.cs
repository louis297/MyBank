using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>
/// What the backend watch keeps of its questions (CH9 R27, CH7 R25): the last business date, whether the last question was
/// answered, when the last answer came, and since when there has been none. It is of one host since its start, and nothing
/// in the bank decides by it.
/// </summary>
public sealed record BackendPicture
{
    /// <summary>The picture before the first question has ended.</summary>
    public static readonly BackendPicture Unknown = new();

    private BackendPicture()
    {
    }

    /// <summary>The last business date the backend gave, or none yet.</summary>
    public BusinessDate? BusinessDate { get; private init; }

    /// <summary>Whether the last question was answered, or null before one has ended.</summary>
    public bool? Answered { get; private init; }

    /// <summary>When the last answered question was answered, or null when none has been.</summary>
    public DateTimeOffset? AnsweredAt { get; private init; }

    /// <summary>When the first question of the present run of unanswered ones ended. Null while the last one was answered.</summary>
    public DateTimeOffset? UnansweredSince { get; private init; }

    /// <summary>The picture after a question that was answered.</summary>
    public BackendPicture AfterAnswer(BusinessDate date, DateTimeOffset at) => new() { BusinessDate = date, Answered = true, AnsweredAt = at };

    /// <summary>The picture after a question that was not. The last date and the time of the last answer stay.</summary>
    public BackendPicture AfterNoAnswer(DateTimeOffset at) => this with { Answered = false, UnansweredSince = UnansweredSince ?? at };

    /// <summary>The whole seconds from the last answer to the moment of reading, or null when there has been no answer (CH7 R27).</summary>
    public long? SecondsSinceAnswer(DateTimeOffset now) => AnsweredAt is { } at ? (long)(now - at).TotalSeconds : null;
}
