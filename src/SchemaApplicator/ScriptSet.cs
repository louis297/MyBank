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

    /// <summary>The scripts the assembly carries: the files of database/schema/, in the order of their names (SK2 R2).</summary>
    public static ScriptSet Carried { get; } = ReadCarried();

    public int Count => _scripts.Count;

    public Script this[int index] => _scripts[index];

    /// <summary>
    /// Why the set is not in order: one entry for each name of the wrong form, each missing number and each
    /// repeated number. Empty when the set is in order.
    /// </summary>
    public IReadOnlyList<string> OrderProblems()
    {
        var problems = _scripts
            .Where(script => script.Number is null)
            .Select(script => $"{script.FileName} is not a name of the form NNNN_short_title.sql")
            .ToList();

        var byNumber = _scripts
            .Where(script => script.Number is not null)
            .GroupBy(script => script.Number!.Value)
            .OrderBy(group => group.Key)
            .ToList();
        var highest = byNumber.Count == 0 ? 0 : byNumber[^1].Key;

        for (var number = 1; number <= highest; number++)
        {
            if (byNumber.All(group => group.Key != number))
            {
                problems.Add($"no script is numbered {number}");
            }
        }

        foreach (var group in byNumber)
        {
            if (group.Key < 1)
            {
                problems.Add($"{string.Join(", ", group.Select(script => script.FileName))} is numbered {group.Key}; numbers start at 1");
            }
            else if (group.Count() > 1)
            {
                problems.Add($"two or more scripts are numbered {group.Key}: {string.Join(", ", group.Select(script => script.FileName))}");
            }
        }

        return problems;
    }

    private static ScriptSet ReadCarried()
    {
        const string prefix = "schema/";
        var assembly = typeof(ScriptSet).Assembly;
        var scripts = new List<Script>();
        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            scripts.Add(new Script(name[prefix.Length..], bytes.ToArray()));
        }

        return new ScriptSet(scripts);
    }

    public IEnumerator<Script> GetEnumerator() => _scripts.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
