using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R28: the routes of the route table and the operations of the description.</summary>
public static class RouteCheck
{
    /// <summary>
    /// Each route that is no operation of the description; and, when the landed version is the described one, each
    /// operation that is no route.
    /// </summary>
    public static IReadOnlyList<string> Run(IEnumerable<(string Method, string Path)> routes, JsonObject description, bool landedIsDescribed)
    {
        var mapped = routes.Select(route => (Method: route.Method.ToUpperInvariant(), route.Path)).ToList();
        var operations = Operation.All(description).Select(operation => (operation.Method, operation.Path)).ToList();
        var failures = mapped
            .Where(route => !operations.Contains(route))
            .Select(route => $"the route {route.Method} {route.Path} is no operation of the description")
            .ToList();
        if (landedIsDescribed)
        {
            failures.AddRange(operations
                .Where(operation => !mapped.Contains(operation))
                .Select(operation => $"the operation {operation.Method} {operation.Path} is no route of the route table"));
        }

        return failures;
    }
}
