namespace MyBank.Core.Products.Domain;

/// <summary>The day counts that a core knows (PE1 R14): those that it is composed with.</summary>
public sealed class DayCounts
{
    private readonly Dictionary<DayCountWord, IDayCount> _known;

    /// <summary>The day counts of a core. Throws when two have one word.</summary>
    public DayCounts(params IEnumerable<IDayCount> known) => throw new NotImplementedException($"{known}{_known}");

    /// <summary>The day count of the word, or null when the core knows none.</summary>
    public IDayCount? Find(DayCountWord word) => throw new NotImplementedException();
}
