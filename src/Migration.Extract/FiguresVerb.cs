namespace MyBank.Migration.Extract;

/// <summary>
/// MG8 R15: the verb <c>figures &lt;extract&gt; &lt;since&gt; &lt;file&gt;</c>. It reads the second extract of a parallel run and writes the legacy figures, or writes
/// no file and says why. It reads no environment variable and no clock, and asks nothing of Fineract.
/// </summary>
internal static class FiguresVerb
{
    public const string Name = "figures";

    public const string Usage = "figures <extract> <since> <file>";

    public static string? WhatIsWrong(IReadOnlyList<string> arguments) => throw new NotImplementedException();

    public static Task<int> Run(IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time) =>
        throw new NotImplementedException();
}
