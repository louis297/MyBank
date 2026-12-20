namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R8: what an advance of a business date found when it read Fineract: to be advanced, advanced already, or
/// refused with its reason. Exactly one of the three. "To be advanced" only when Fineract's business date is the date
/// advanced, every job is off, and <c>ACC_RBAL</c> is there and not running.
/// </summary>
public abstract record Finding
{
    private Finding()
    {
    }

    /// <summary>The date is to be advanced. <see cref="UsedJob"/> is <c>ACC_RBAL</c> as it was read.</summary>
    public sealed record ToAdvance(Job UsedJob) : Finding;

    /// <summary>Fineract's business date is the day after the date: it was advanced already.</summary>
    public sealed record AdvancedAlready : Finding;

    public sealed record Refused(string Reason) : Finding;

    /// <summary>What an advance of <paramref name="date"/> finds, given Fineract's business date and its jobs.</summary>
    public static Finding Of(DateOnly? held, IReadOnlyList<Job> jobs, DateOnly date)
    {
        if (held == date.AddDays(1))
        {
            return new AdvancedAlready();
        }

        if (held is not { } business)
        {
            return new Refused("Fineract has no business date. open comes first: it sets the first business date.");
        }

        if (business != date)
        {
            return new Refused(
                $"Fineract's business date is {BusinessDates.Text(business)}, not {BusinessDates.Text(date)}. An advance ends the " +
                "business date Fineract has, and moves it on by one day only.");
        }

        var on = jobs.Where(job => job.Active).Select(job => job.ShortName).ToArray();
        if (on.Length > 0)
        {
            return new Refused($"The jobs {string.Join(", ", on)} are on, and no job may run by itself. open comes first: it switches every job off.");
        }

        if (jobs.FirstOrDefault(job => job.ShortName == Job.Used) is not { } used)
        {
            return new Refused($"Fineract lists no job {Job.Used}. Its image is another one than the pinned image.");
        }

        return used.Running
            ? new Refused($"The job {Job.Used} is running already: something else started it.")
            : new ToAdvance(used);
    }
}
