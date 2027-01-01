namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R2: a verb that the legacy side of the migration tool offers to the command: its name, how it is written, and what
/// carries it out. It is the one public type of this project, and it names nothing of the command's own.
/// </summary>
public sealed class LegacySideVerb
{
    private readonly Func<IReadOnlyList<string>, string?> _whatIsWrong;
    private readonly Func<IReadOnlyList<string>, Func<string, string?>, TextWriter, TextWriter, TimeProvider, Task<int>> _run;

    private LegacySideVerb(
        string name,
        string usage,
        Func<IReadOnlyList<string>, string?> whatIsWrong,
        Func<IReadOnlyList<string>, Func<string, string?>, TextWriter, TextWriter, TimeProvider, Task<int>> run) =>
        (Name, Usage, _whatIsWrong, _run) = (name, usage, whatIsWrong, run);

    /// <summary>Every verb of the legacy side.</summary>
    public static IReadOnlyList<LegacySideVerb> All { get; } =
    [
        new(ExtractVerb.Name, ExtractVerb.Usage, ExtractVerb.WhatIsWrong, ExtractVerb.Run),
        new(ProfileVerb.Name, ProfileVerb.Usage, ProfileVerb.WhatIsWrong, ProfileVerb.Run),
        new(PackageVerb.Name, PackageVerb.Usage, PackageVerb.WhatIsWrong, PackageVerb.Run),
        new(FiguresVerb.Name, FiguresVerb.Usage, FiguresVerb.WhatIsWrong, FiguresVerb.Run),
    ];

    /// <summary>The name of the verb, as it is written after the command.</summary>
    public string Name { get; }

    /// <summary>The verb with its arguments, for a person.</summary>
    public string Usage { get; }

    /// <summary>What is wrong with the arguments after the verb, or null when nothing is.</summary>
    public string? WhatIsWrong(IReadOnlyList<string> arguments) => _whatIsWrong(arguments);

    /// <summary>
    /// Carries the verb out and gives back the exit code of R5. <paramref name="environment"/> gives an environment
    /// variable by its name, or null when it is not set.
    /// </summary>
    public Task<int> Run(
        IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time) =>
        _run(arguments, environment, output, error, time);
}
