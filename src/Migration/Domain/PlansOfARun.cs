using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>The plans of a parallel run: every step of every date, in the order in which they are booked.</summary>
/// <param name="Dates">The dates.</param>
/// <param name="Steps">The steps. Each says by its reference on which date it is booked.</param>
internal sealed record PlansOfARun(DatesOfARun Dates, IReadOnlyList<Step> Steps)
{
    /// <summary>The steps of one date. A date may have none.</summary>
    public IReadOnlyList<Step> Of(BusinessDate date) => [.. Steps.Where(step => step.BookedOn == date)];
}
