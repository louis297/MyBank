namespace MyBank.Migration.Domain;

/// <summary>
/// MG5 R15: how a load cuts records into pages: each page is the longest run of records, in their order, that has no more records and weighs no more than it may.
/// The same records give the same pages in every run, so a page that is asked for again finds its work done.
/// </summary>
internal static class Pages
{
    /// <summary>The pages of records that may be this many to a page.</summary>
    public static IEnumerable<IReadOnlyList<T>> Of<T>(IEnumerable<T> records, int most) => Of(records, most, _ => 0, 0);

    /// <summary>The same, of records that weigh something, such as the holds of an account.</summary>
    /// <param name="records">The records.</param>
    /// <param name="most">How many a page has at most.</param>
    /// <param name="weight">What one record weighs. None weighs more than a page may.</param>
    /// <param name="heaviest">What the records of a page weigh together at most.</param>
    public static IEnumerable<IReadOnlyList<T>> Of<T>(IEnumerable<T> records, int most, Func<T, int> weight, int heaviest)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(weight);
        var (page, weighs) = (new List<T>(), 0);
        foreach (var record in records)
        {
            if (page.Count == most || (page.Count > 0 && weighs + weight(record) > heaviest))
            {
                yield return page;
                (page, weighs) = ([], 0);
            }

            page.Add(record);
            weighs += weight(record);
        }

        if (page.Count > 0)
        {
            yield return page;
        }
    }
}
