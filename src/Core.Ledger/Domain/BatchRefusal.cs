using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>Why a batch is not begun, or not ended (MG5 R10 and R11), with what was found. A refusal writes nothing.</summary>
public abstract record BatchRefusal
{
    private BatchRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry and in what a load says.</summary>
    public string Word { get; }

    /// <summary>The batch was begun with another package, or as at another day.</summary>
    public sealed record OtherPackage() : BatchRefusal("otherPackage");

    /// <summary>The batch has ended, on the business date that is given: a batch number loads once.</summary>
    public sealed record BatchLoaded(BusinessDate EndedOn) : BatchRefusal("batchLoaded");

    /// <summary>The day as at is not the day before the business date, which is given (MG3 R6).</summary>
    public sealed record NotTheDayBefore(BusinessDate BusinessDate) : BatchRefusal("notTheDayBefore");

    /// <summary>The batch was not begun, so it cannot end.</summary>
    public sealed record NotBegun() : BatchRefusal("notBegun");
}
