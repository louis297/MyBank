using Microsoft.AspNetCore.Http;

namespace MyBank.Channels.Frame;

/// <summary>
/// Finds the route of a request in the route table (CH1 R21). A path is matched whole, an empty segment counted as one (CH11 R13):
/// a literal segment matches without regard to letter case, as ASP.NET Core matches it, and a parameter {name} matches one
/// segment that is not empty. Its value is the segment as the server gives it: the server has decoded the path once, and nothing
/// decodes it again (CH11 R12). A method is compared exactly (CH11 R14).
/// </summary>
internal sealed class RouteMatcher(IReadOnlyList<ContractRoute> routes)
{
    private readonly (ContractRoute Route, string[] Segments)[] _routes =
        [.. routes.Select(route => (route, route.Path.Split('/')))];

    /// <summary>The route of the method and the path, with the values of its parameters; or else the methods the path has, none when no route has it.</summary>
    public Match Find(string method, PathString path)
    {
        var segments = (path.Value ?? string.Empty).Split('/');
        var allowed = new List<string>();
        foreach (var (route, pattern) in _routes)
        {
            if (Values(pattern, segments) is not { } values)
            {
                continue;
            }

            if (string.Equals(route.Method, method, StringComparison.Ordinal))
            {
                return new Match(route, values, []);
            }

            allowed.Add(route.Method);
        }

        return new Match(null, null, allowed);
    }

    private static Dictionary<string, string>? Values(string[] pattern, string[] segments)
    {
        if (pattern.Length != segments.Length)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < pattern.Length; index++)
        {
            if (pattern[index] is ['{', .. var name, '}'])
            {
                if (segments[index].Length == 0)
                {
                    return null;
                }

                values[name] = segments[index];
            }
            else if (!string.Equals(pattern[index], segments[index], StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return values;
    }

    /// <summary>The route found and its values; or no route, and the methods that the path has.</summary>
    public sealed record Match(ContractRoute? Route, IReadOnlyDictionary<string, string>? Values, IReadOnlyList<string> Allowed);
}
