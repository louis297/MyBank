namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R2: a verb that the legacy side of the migration tool offers to the command: its name, and what carries it out. It
/// is the one public type of this project, and it names nothing of the command's own.
/// </summary>
public sealed class LegacySideVerb
{
    private LegacySideVerb(string name) => Name = name;

    /// <summary>Every verb of the legacy side.</summary>
    public static IReadOnlyList<LegacySideVerb> All { get; } = [];

    /// <summary>The name of the verb, as it is written after the command.</summary>
    public string Name { get; }
}
