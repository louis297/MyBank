using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Eod.Runs;
using MyBank.Platform;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Eod;

/// <summary>
/// The operator routes of Core.Eod (PE3 R26, ADR 0007 point 43): one public table, which bank-api hands to the operator frame beside those of the
/// other core projects. It has the read of a run and nothing else: no route starts a run, runs a step, passes over one, or writes the record.
/// </summary>
public static class OperatorRoutes
{
    private const string BusinessDateField = "businessDate";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R22: reads the run of a business date.
        new("GET", $"/operator/core/eod-runs/{{{BusinessDateField}}}", [], ReadRun),
    ];

    private static async Task<OperatorAnswer> ReadRun(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(request.Values[BusinessDateField], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return new OperatorAnswer.Invalid($"The value '{BusinessDateField}' of the path is no business date: it is a date of the calendar, written YYYY-MM-DD, in digits.");
        }

        return await request.Services.GetRequiredService<RunReading>().Read(BusinessDate.FromDateOnly(date), cancellationToken) is { } run
            ? new OperatorAnswer.Result(new RunBody(
                "found", run.Date.ToString(), Word(run.State), TextOf(run.ClosingSince), TextOf(run.ClosedAt),
                run.Steps.Select(step => new StepBody(step.Step.Value, Word(step.State), TextOf(step.BegunAt), TextOf(step.EndedAt), step.Count?.Value))))
            : new OperatorAnswer.Result(new { outcome = "unknownBusinessDate" });
    }

    private static string? TextOf(DateTimeOffset? at) => at is { } instant ? InstantText.Of(instant) : null;

    private static string Word(RunState state) => state switch
    {
        RunState.NotBegun => "notBegun",
        RunState.UnderWay => "underWay",
        RunState.Ended => "ended",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "No such state of a run."),
    };

    private static string Word(StepState state) => state switch
    {
        StepState.NotBegun => "notBegun",
        StepState.Begun => "begun",
        StepState.Ended => "ended",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "No such state of a step."),
    };

    /// <summary>A run on the wire. A time that the date does not have yet is left out.</summary>
    private sealed record RunBody(
        string Outcome,
        string BusinessDate,
        string Run,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosingSinceDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosedDateTime,
        IEnumerable<StepBody> Steps);

    /// <summary>A step on the wire. What it does not have yet is left out.</summary>
    private sealed record StepBody(
        string Step,
        string State,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BegunDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EndedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Counted);
}
