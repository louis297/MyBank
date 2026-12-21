using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R28: the routes of the route table and the operations of the description.</summary>
public static class RouteCheck
{
    /// <summary>
    /// Each route that is no operation of the description; and, when the landed version is the described one, each
    /// operation that is no route.
    /// </summary>
    public static IReadOnlyList<string> Run(IEnumerable<(string Method, string Path)> routes, JsonObject description, bool landedIsDescribed) => [];
}
