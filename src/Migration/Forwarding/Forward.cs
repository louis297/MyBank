using System.Globalization;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Forwarding;

/// <summary>MG8 R19: gives the new core the business of a parallel run, one step at a time, waiting for each answer.</summary>
/// <param name="core">The core.</param>
/// <param name="business">What the core is asked for each step.</param>
/// <param name="pause">Waits for a time.</param>
/// <param name="output">What the verb did.</param>
internal sealed class Forward(ICoreOfARun core, BusinessOfARun business, Func<TimeSpan, CancellationToken, Task> pause, TextWriter output)
{
    /// <summary>How often a step is asked again that the core could not take at the moment, and how long is waited before each.</summary>
    private const int MostAgain = 10;

    private static readonly TimeSpan BeforeAgain = TimeSpan.FromSeconds(1);

    /// <summary>Books the plan of a date, which is the core's business date. What is booked stays, whatever stops it.</summary>
    /// <exception cref="RunRefused">The core refused a step, or could not take it in time. No later step was asked.</exception>
    public async Task Book(BusinessDate date, CancellationToken cancellationToken)
    {
        var (carriedOut, found, leftOut) = (0, 0, 0);
        foreach (var step in business.Of(date))
        {
            if (step.Asked is AskedOfTheCore.Nothing)
            {
                leftOut++;
            }
            else if (await Ask(step, cancellationToken) is AnswerToAStep.Done)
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

    private async Task<AnswerToAStep> Ask(StepOfARun step, CancellationToken cancellationToken)
    {
        for (var again = 0; ; again++)
        {
            switch (await core.Ask(step, cancellationToken))
            {
                case AnswerToAStep.Refused { Why: var why }:
                    throw new RunRefused($"{NameOf(step)}: the core refuses it: {why}. The run stops. What was booked stays, and no later step was asked.");
                case AnswerToAStep.TryAgainLater when again == MostAgain:
                    throw new RunRefused($"{NameOf(step)}: the core is taking no business, or not at the moment. Run the same command again later: it goes on from here.");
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
