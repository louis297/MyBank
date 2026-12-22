using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace MyBank.Channels.Frame;

/// <summary>
/// How the frame reads the query of a request (CH3 R14): the parameters that the route names, each at most once, with
/// its name matched exactly and its value decoded. It reads the query string itself, because the framework's own
/// collection takes Cursor for cursor.
/// </summary>
internal static class QueryReading
{
    /// <summary>How much of a name a detail shows: a detail has a greatest length, and a name has none.</summary>
    private const int NameShown = 100;

    /// <summary>The parameters by name; or none, and what is wrong with the query.</summary>
    public sealed record Reading(IReadOnlyDictionary<string, string>? Parameters, string? Problem);

    public static Reading Read(QueryString query, IReadOnlyList<string> named)
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in new QueryStringEnumerable(query.Value))
        {
            var name = pair.DecodeName().ToString();
            if (!named.Contains(name, StringComparer.Ordinal))
            {
                return new Reading(null, $"The route has no query parameter {Shown(name)}.");
            }

            if (!parameters.TryAdd(name, pair.DecodeValue().ToString()))
            {
                return new Reading(null, $"The query parameter {Shown(name)} is there twice.");
            }
        }

        return new Reading(parameters, null);
    }

    /// <summary>A name that a client sent, as a detail shows it.</summary>
    public static string Shown(string name) => $"'{string.Concat(name.EnumerateRunes().Take(NameShown))}'";
}
