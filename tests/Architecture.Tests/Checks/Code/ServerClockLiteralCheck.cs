using System.Text.RegularExpressions;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R6 (ADR 0003 point 9): in every project, no literal holds a name of a function of the database server's
/// clock as a whole word, in any letter case. A name stands as a whole word when the character before it and the
/// character after it, if there is one, is not a letter, a digit, '_', '@', '#' or '$'.
/// </summary>
public static class ServerClockLiteralCheck
{
    private const string WordCharacter = @"[\p{L}\p{Nd}_@#$]";

    private static readonly IReadOnlyList<(string Name, Regex Pattern)> Patterns = ServerClockNames.Names
        .Select(name => (name, new Regex(
            $"(?<!{WordCharacter}){Regex.Escape(name)}(?!{WordCharacter})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
        .ToList();

    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code) =>
        from use in code.Literals
        from pattern in Patterns
        where pattern.Pattern.IsMatch(use.Text)
        select new CodeFailure(
            project.File, TypeKinds.OwnerName(use.Owner), pattern.Name, Adr0003.Point(9), use.Place.Source, use.Place.Line);
}
