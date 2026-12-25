namespace MyBank.Core.Eod.Domain;

/// <summary>Where a run goes on (PE3 R13 and R14). It is decided by what the record says has ended, and by nothing else.</summary>
public static class StepOrder
{
    /// <summary>The first step of the list that has not ended for the business date, or null when only the finish is left.</summary>
    /// <param name="list">The step list, in its order.</param>
    /// <param name="ended">The steps that have ended for the date.</param>
    public static StepName? Next(IEnumerable<StepName> list, IReadOnlySet<StepName> ended) =>
        list.FirstOrDefault(step => !ended.Contains(step));
}
