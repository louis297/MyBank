using System.Globalization;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Forwarding;

/// <summary>
/// MG8 R19 to R22: gives the new core the business of a parallel run, one step at a time, waiting for each answer, and has each date closed when it is booked. It
/// begins at the core's business date, so a run that was stopped goes on where it was.
/// </summary>
/// <param name="core">The core.</param>
/// <param name="dates">The core's business date.</param>
/// <param name="comparisons">What the core says of its own books.</param>
/// <param name="business">What the core is asked for each step.</param>
/// <param name="pause">Waits for a time.</param>
/// <param name="time">The clock.</param>
/// <param name="output">What the verb did.</param>
internal sealed class Forward(
    ICoreOfARun core,
    BusinessDateReading dates,
    OwnComparisons comparisons,
    BusinessOfARun business,
    Func<TimeSpan, CancellationToken, Task> pause,
    TimeProvider time,
    TextWriter output)
{
    /// <summary>How often a step is asked again that the core could not take at the moment, and how long is waited before each.</summary>
    private const int MostAgain = 10;

    private static readonly TimeSpan BeforeAgain = TimeSpan.FromSeconds(1);

    /// <summary>How long is waited between two reads of the business date, and for how long a close is waited for at most.</summary>
    private static readonly TimeSpan BetweenReads = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan LongestClose = TimeSpan.FromSeconds(600);

    /// <summary>
    /// Books and closes each date from the core's business date to the last of the run. It gives whether the core's own comparisons agreed after each, and after the close
    /// that came before the business date: an earlier start may have been stopped before it said so, or have said that they differ.
    /// </summary>
    /// <param name="current">The core's business date: one of the run, or the day after it.</param>
    /// <param name="cancellationToken">Ends the run.</param>
    /// <exception cref="RunRefused">Something stopped the run.</exception>
    public async Task<bool> Run(CurrentBusinessDate current, CancellationToken cancellationToken)
    {
        var businessDate = current.Date;

        // While the date closes, the steps of EOD write. What they write is compared when this start has waited for the close.
        var agrees = businessDate <= business.Dates.First || current.State != BusinessDateState.Open || await Compare(businessDate.AddDays(-1), cancellationToken);
        if (businessDate > business.Dates.Last)
        {
            await output.WriteLineAsync("nothing-to-book every date of the run is closed");
        }

        for (var date = businessDate; date <= business.Dates.Last; date = date.AddDays(1))
        {
            await Book(date, cancellationToken);
            await Close(date, cancellationToken);
            agrees &= await Compare(date, cancellationToken);
        }

        await output.WriteLineAsync("forward ended");
        return agrees;
    }

    /// <summary>R21: says what the core says of its own books once a date has closed, and gives whether all of it agrees.</summary>
    private async Task<bool> Compare(BusinessDate date, CancellationToken cancellationToken)
    {
        var (line, agrees) = await comparisons.AfterTheClose(date, cancellationToken);
        await output.WriteLineAsync(line);
        return agrees;
    }

    /// <summary>Books the plan of a date, which is the core's business date. What is booked stays, whatever stops it.</summary>
    private async Task Book(BusinessDate date, CancellationToken cancellationToken)
    {
        var (carriedOut, found, leftOut) = (0, 0, 0);
        foreach (var step in business.Of(date))
        {
            if (step.Asked is AskedOfTheCore.Nothing)
            {
                leftOut++;
            }
            else if (await Ask(NameOf(step), () => core.Ask(step, cancellationToken), cancellationToken) is AnswerToAStep.Done)
            {
                carriedOut++;
            }
            else
            {
                found++;
            }
        }

        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"booked {date} {carriedOut} {found} {leftOut}"));
    }

    /// <summary>R20: asks for the close of a date, and waits until the next one is open. <c>bank-worker</c> closes it.</summary>
    private async Task Close(BusinessDate date, CancellationToken cancellationToken)
    {
        await Ask($"The close of {date}", () => core.RequestClose(date, cancellationToken), cancellationToken, " The core has to be in fast-forward, and bank-worker has to be running.");
        for (var began = time.GetTimestamp(); !await IsOpen(date.AddDays(1), cancellationToken); await pause(BetweenReads, cancellationToken))
        {
            if (time.GetElapsedTime(began) >= LongestClose)
            {
                throw new RunRefused(
                    $"The close of {date} was asked for, and the date is not closed after {LongestClose.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds. bank-worker closes it: it has to be " +
                    "running, and the core in fast-forward. Then run the same command again: it goes on from here.");
            }
        }
    }

    private async Task<bool> IsOpen(BusinessDate date, CancellationToken cancellationToken) =>
        (await dates.Picture(cancellationToken)).Current is { State: BusinessDateState.Open } current && current.Date == date;

    /// <summary>Asks the core for one thing until it has answered, or until it was asked often enough.</summary>
    /// <param name="what">What is asked for, as a message names it.</param>
    /// <param name="ask">Asks.</param>
    /// <param name="cancellationToken">Ends the run.</param>
    /// <param name="advice">What else is said of a refusal.</param>
    private async Task<AnswerToAStep> Ask(string what, Func<Task<AnswerToAStep>> ask, CancellationToken cancellationToken, string advice = "")
    {
        for (var again = 0; ; again++)
        {
            switch (await ask())
            {
                case AnswerToAStep.Refused { Why: var why }:
                    throw new RunRefused($"{what}: the core refuses it: {why}.{advice} The run stops. What was booked stays, and no later step was asked.");
                case AnswerToAStep.TryAgainLater when again == MostAgain:
                    throw new RunRefused($"{what}: the core is taking no business, or not at the moment. Run the same command again later: it goes on from here.");
                case AnswerToAStep.TryAgainLater:
                    await pause(BeforeAgain, cancellationToken);
                    break;
                case var answer:
                    return answer;
            }
        }
    }

    private static string NameOf(StepOfARun step) => $"{step.Step.Reference} {step.Step.Kind} on {step.Step.Account}";
}
