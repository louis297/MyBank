namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// One broken rule of the script tests (SK2 R31): the file it was found in (a name in the folder, with "/" after
/// a subfolder, or "." for the folder itself), the line (0 when the failure is about a file or the folder), what
/// was found, and the ADR point it breaks.
/// </summary>
public sealed record ScriptFailure(string File, int Line, string Found, string AdrPoint)
{
    public override string ToString() => $"{File}:{Line}: {Found} ({AdrPoint})";
}
