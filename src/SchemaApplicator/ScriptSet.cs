using System.Collections;

namespace MyBank.SchemaApplicator;

/// <summary>A list of schema scripts (SK2 R3).</summary>
public sealed class ScriptSet : IReadOnlyList<Script>
{
    private readonly List<Script> _scripts;

    public ScriptSet(IEnumerable<Script> scripts)
    {
        _scripts = [.. scripts];
    }

    public int Count => _scripts.Count;

    public Script this[int index] => _scripts[index];

    /// <summary>
    /// Why the set is not in order: one entry for each name of the wrong form, each missing number and each
    /// repeated number. Empty when the set is in order.
    /// </summary>
    public IReadOnlyList<string> OrderProblems() => throw new NotImplementedException();

    public IEnumerator<Script> GetEnumerator() => _scripts.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
