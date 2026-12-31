namespace MyBank.Migration.Packages;

/// <summary>
/// MG5 R5 to R7: a folder that is no package, or one that does not hold what the form says. The message is for a person. It names the file, the line and
/// the member, and holds no name of a customer, no tax number and nothing of the line's text.
/// </summary>
internal sealed class PackageRefused(string message) : Exception(message);

/// <summary>A line of a file of a package, as a refusal names it.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="Line">The number of the line, from 1.</param>
internal sealed record Place(string File, int Line)
{
    /// <summary>The refusal of the line for a member of it.</summary>
    public PackageRefused Refused(string member, string why) => new($"{File}, line {Line}, {member}: {why}");

    /// <summary>The refusal of the line as a whole.</summary>
    public PackageRefused Refused(string why) => new($"{File}, line {Line}: {why}");
}
