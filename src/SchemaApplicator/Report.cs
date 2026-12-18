using System.Collections;

namespace MyBank.SchemaApplicator;

/// <summary>What a run gives back: every thing it created or applied, in order. Empty when nothing changed.</summary>
public sealed class Report : IReadOnlyList<string>
{
    private readonly List<string> _entries = [];

    public int Count => _entries.Count;

    public string this[int index] => _entries[index];

    public void Add(string entry) => _entries.Add(entry);

    public void AddRange(IEnumerable<string> entries) => _entries.AddRange(entries);

    public IEnumerator<string> GetEnumerator() => _entries.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
