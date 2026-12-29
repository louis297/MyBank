using MyBank.Core.Eod.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Steps;

/// <summary>
/// A step of EOD (PE3 R10): a named piece of the work of one close. Its work is a call of the public interface of the core project that owns the
/// rule, which does not know that there are steps.
/// </summary>
/// <remarks>
/// A step keeps four things. It can be run again for the same date, from its start, and leaves the books as one run that was not stopped leaves
/// them. It works in pages, each in a module transaction of its own that takes the closing date first and writes under a key that names the date.
/// Each transaction leaves the books whole. It decides by the books and by the date that it is given, and reads no system time. It never starts or
/// finishes a close, and never writes the record.
/// </remarks>
public interface IEodStep
{
    StepName Name { get; }

    /// <summary>Does the part of the close of the business date that the step is there for.</summary>
    /// <param name="date">The business date, which is closing. The step works on no other.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: the step begins no further page, and answers not ended.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken);
}

/// <summary>What a step answers. A step that fails throws.</summary>
public abstract record StepOutcome
{
    private StepOutcome()
    {
    }

    /// <summary>The work of the step is done for the business date.</summary>
    public sealed record Ended(StepCount Count) : StepOutcome;

    /// <summary>The step was asked to stop before its work was done. The next run of the date runs it again.</summary>
    public sealed record StopAsked : StepOutcome;

    /// <summary>The store did not grant its locks, or the core said "try again later". The next run of the date runs the step again.</summary>
    public sealed record TryAgainLater : StepOutcome;

    /// <summary>The step found that the business date is closed: another run has overtaken this one, and did the rest of the work.</summary>
    public sealed record DateClosed : StepOutcome;
}
