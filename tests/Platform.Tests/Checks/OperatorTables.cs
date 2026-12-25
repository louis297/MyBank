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
public static partial class OperatorTables
{
    public static IReadOnlyList<string> AboveTheHosts { get; } =
    [
        "Primitives", "Platform", "Core.Ledger", "Core.Products", "Core.Accounts", "Core.Interest", "Core.Eod", "Backends.Port",
        "Backends.Fineract", "Backends.NewCore", "Payments", "Channels",
    ];

    /// <summary>The segment under /operator/ of each project that may have operator routes (ADR 0007 points 7 and 44).</summary>
    private static readonly Dictionary<string, string> Segments = new(StringComparer.Ordinal)
    {
        ["Channels"] = "channels",
        ["Payments"] = "payments",
        ["Core.Ledger"] = "core",
        ["Core.Products"] = "core",
        ["Core.Accounts"] = "core",
        ["Core.Interest"] = "core",
        ["Core.Eod"] = "core",
    };

    /// <summary>Every route of every public table of operator routes in the assemblies of the projects above the hosts.</summary>
    public static IReadOnlyList<TableRoute> Discover() =>
        [.. Tables().SelectMany(table => table.Routes.Select(route => new TableRoute(table.Project, route.Method, route.Path)))];

    /// <summary>The projects whose assemblies hold a table, found by <see cref="Discover"/>.</summary>
    public static IReadOnlyList<string> ProjectsWithTables() => [.. Tables().Select(table => table.Project).Distinct()];

    /// <summary>Each failure of the routes against the rules and against the note's text. A failure names the route or the row.</summary>
    public static IReadOnlyList<string> Check(IReadOnlyList<TableRoute> routes, string note)
    {
        var failures = new List<string>();
        foreach (var route in routes)
        {
            failures.AddRange(RuleFailures(route).Select(failure => $"{route}: {failure}"));
        }

        failures.AddRange(routes.GroupBy(route => (route.Method, route.Path)).Where(group => group.Count() > 1)
            .Select(group => $"{group.First()}: two routes have this method and this path"));

        if (!FrontMatter().IsMatch(note))
        {
            failures.Add("docs/operator-routes.md: the note has no front matter with the status note");
        }

        var rows = Rows(note);
        failures.AddRange(routes.Where(route => !rows.Contains((route.Method, route.Path)))
            .Select(route => $"{route}: the route has no row in docs/operator-routes.md"));
        failures.AddRange(rows.Where(row => !routes.Any(route => route.Method == row.Method && route.Path == row.Path))
            .Select(row => $"{row.Method} {row.Path}: the row of docs/operator-routes.md has no route"));
        return failures;
    }

    private static IEnumerable<string> RuleFailures(TableRoute route)
    {
        if (route.Method is not ("GET" or "POST"))
        {
            yield return "an operator route's method is GET or POST";
        }

        var prefix = Segments.TryGetValue(route.Project, out var segment) ? $"/operator/{segment}/" : null;
        if (prefix is null)
        {
            yield return $"{route.Project} may have no operator route";
        }
        else if (!route.Path.StartsWith(prefix, StringComparison.Ordinal))
        {
            yield return $"a route of {route.Project} has a path under {prefix}";
        }

        foreach (var part in route.Path.Trim('/').Split('/'))
        {
            if (part.StartsWith('{'))
            {
                if (!Parameter().IsMatch(part))
                {
                    yield return $"the parameter {part} is not a word in lowerCamelCase";
                }
            }
            else if (!Literal().IsMatch(part))
            {
                yield return $"the segment '{part}' is not in lower case with hyphens";
            }
        }
    }

    /// <summary>The method and the path of each row of the note's table.</summary>
    private static HashSet<(string Method, string Path)> Rows(string note) =>
    [
        .. Row().Matches(note).Select(match => (match.Groups["method"].Value, match.Groups["path"].Value)),
    ];

    private static IEnumerable<(string Project, IReadOnlyList<OperatorRoute> Routes)> Tables()
    {
        foreach (var project in AboveTheHosts)
        {
            if (!File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, $"MyBank.{project}.dll")))
            {
                continue;
            }

            var assembly = Assembly.Load(new AssemblyName($"MyBank.{project}"));
            foreach (var type in assembly.GetExportedTypes())
            {
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Static)
                    .Where(property => property.PropertyType == typeof(IReadOnlyList<OperatorRoute>)))
                {
                    yield return (project, (IReadOnlyList<OperatorRoute>)property.GetValue(null)!);
                }

                foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(field => field.FieldType == typeof(IReadOnlyList<OperatorRoute>)))
                {
                    yield return (project, (IReadOnlyList<OperatorRoute>)field.GetValue(null)!);
                }
            }
        }
    }

    [GeneratedRegex(@"\A---\n(?:.*\n)*?status: note\n(?:.*\n)*?---\n")]
    private static partial Regex FrontMatter();

    [GeneratedRegex(@"^\| `(?<method>[A-Z]+)` \| `(?<path>/[^`]*)` \|", RegexOptions.Multiline)]
    private static partial Regex Row();

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex Literal();

    [GeneratedRegex("^{[a-z][A-Za-z0-9]*}$")]
    private static partial Regex Parameter();
}
