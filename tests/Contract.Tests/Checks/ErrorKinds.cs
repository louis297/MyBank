using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>An error kind of the description's x-error-kinds, with its statuses, the usual one first (CH1 R9).</summary>
public sealed record ErrorKinds(string Kind, IReadOnlyList<int> Statuses)
{
    /// <summary>The kinds of x-error-kinds in their order, each with the statuses that are whole numbers.</summary>
    public static IReadOnlyList<ErrorKinds> Of(JsonObject description) => [];
}
