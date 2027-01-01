using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Forwarding;

/// <summary>
/// What a parallel run asks of the core (MG8 R17). It stands behind one interface, so that a test can stop a run between any two steps, as a kill would.
/// </summary>
internal interface ICoreOfARun
{
    /// <summary>Asks the core for what a step is there. The step is asked something: a step that is asked nothing never comes here.</summary>
    Task<AnswerToAStep> Ask(StepOfARun step, CancellationToken cancellationToken);

    /// <summary>Asks the core for the close of a date, as the operator route does (R20). It closes nothing: <c>bank-worker</c> carries the request out.</summary>
    Task<AnswerToAStep> RequestClose(BusinessDate date, CancellationToken cancellationToken);
}

/// <summary>What the core answered (R19).</summary>
internal abstract record AnswerToAStep
{
    private AnswerToAStep()
    {
    }

    /// <summary>The core carried it out now.</summary>
    public sealed record Done : AnswerToAStep;

    /// <summary>It was done, by an earlier start of the verb.</summary>
    public sealed record Found : AnswerToAStep;

    /// <summary>The core refuses it. The text is the word of the core for the reason.</summary>
    public sealed record Refused(string Why) : AnswerToAStep;

    /// <summary>The core is not taking business, or did not get its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : AnswerToAStep;
}

/// <summary>How a run asks the core and how it waits. A test puts something around the core, and waits for nothing.</summary>
/// <param name="Around">Gives the core that the run is to ask.</param>
/// <param name="Pause">Waits for a time, or null for the usual way, by the clock that the command is handed.</param>
internal sealed record ForwardSetup(Func<ICoreOfARun, ICoreOfARun> Around, Func<TimeSpan, CancellationToken, Task>? Pause)
{
    /// <summary>The core itself, and the clock.</summary>
    public static ForwardSetup Usual { get; } = new(core => core, null);
}
