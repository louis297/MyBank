namespace MyBank.Core.Eod.Domain;

/// <summary>A step that began for a business date, as the record has it.</summary>
/// <param name="Step">Its name.</param>
/// <param name="HasEnded">Whether it has ended.</param>
public sealed record BegunStep(StepName Step, bool HasEnded);

/// <summary>The step for which a step list does not go with the record of a business date (PE3 R11).</summary>
/// <param name="Step">Its name.</param>
/// <param name="IsInTheList">
/// Whether the list has it. When it does, a step after it in the list began for the date and it did not begin before that one. When it does not, the step began for
/// the date and has not ended.
/// </param>
public sealed record StepInTheWay(StepName Step, bool IsInTheList);

/// <summary>Where a run goes on (PE3 R13 and R14), and whether it may (R11). It is decided by the step list and by what the record says, and by nothing else.</summary>
public static class StepOrder
{
    /// <summary>The first step of the list that has not ended for the business date, or null when only the finish is left.</summary>
    /// <param name="list">The step list, in its order.</param>
    /// <param name="ended">The steps that have ended for the date.</param>
    public static StepName? Next(IEnumerable<StepName> list, IReadOnlySet<StepName> ended) =>
        list.FirstOrDefault(step => !ended.Contains(step));

    /// <summary>
    /// The step for which the list does not go with the record of the business date, or null when it does. It does when every step that began and has not ended is in
    /// the list, and when the steps that began and are in the list are the first ones of it, in its order.
    /// </summary>
    /// <param name="list">The step list, in its order.</param>
    /// <param name="begun">The steps that began for the date, in the order in which they did.</param>
    public static StepInTheWay? InTheWay(IReadOnlyList<StepName> list, IReadOnlyList<BegunStep> begun)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(begun);
        if (begun.FirstOrDefault(its => !its.HasEnded && !list.Contains(its.Step)) is { } unknown)
        {
            return new StepInTheWay(unknown.Step, IsInTheList: false);
        }

        var ofTheList = begun.Select(its => its.Step).Where(list.Contains);
        return list.Zip(ofTheList).FirstOrDefault(its => its.First != its.Second) is { First: { } passedOver } ? new StepInTheWay(passedOver, IsInTheList: true) : null;
    }
}
