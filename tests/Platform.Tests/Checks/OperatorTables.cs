using System.Reflection;
using System.Text.RegularExpressions;
using MyBank.Platform.Operator;

namespace MyBank.Platform.Tests.Checks;

/// <summary>An operator route as the check reads it: the project whose table holds it, its method and its path.</summary>
public sealed record TableRoute(string Project, string Method, string Path)
{
    public override string ToString() => $"{Method} {Path} ({Project})";
}

/// <summary>
/// CH2 R61 and R63 (ADR 0007 points 7 to 9, 44, 48 and 52): every module's table of operator routes, found by itself
/// in the assemblies of the projects above the hosts, and held against the module's segment, the two methods, the
/// form of a path, and the note docs/operator-routes.md.
/// </summary>
public static class OperatorTables
{
    public static IReadOnlyList<string> AboveTheHosts { get; } =
    [
        "Primitives", "Platform", "Core.Ledger", "Core.Accounts", "Backends.Port",
        "Backends.Fineract", "Backends.NewCore", "Payments", "Channels",
    ];

    /// <summary>Every route of every public table of operator routes in the assemblies of the projects above the hosts.</summary>
    public static IReadOnlyList<TableRoute> Discover() => throw new NotImplementedException();

    /// <summary>The projects whose assemblies hold a table, found by <see cref="Discover"/>.</summary>
    public static IReadOnlyList<string> ProjectsWithTables() => throw new NotImplementedException();

    /// <summary>Each failure of the routes against the rules and against the note's text. A failure names the route or the row.</summary>
    public static IReadOnlyList<string> Check(IReadOnlyList<TableRoute> routes, string note) => throw new NotImplementedException();
}
