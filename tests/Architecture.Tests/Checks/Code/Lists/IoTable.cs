using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// The table "I/O" of SK4 R4, kept with the test (ADR 0001 point 14): the types of the base class library that
/// domain code may not name. A change is made in the SK4 spec and here in the same change (SK4 R10).
/// </summary>
public static class IoTable
{
    /// <summary>Every type in one of these namespaces, or in a namespace below one.</summary>
    public static IReadOnlyList<string> Namespaces { get; } =
    [
        "System.IO",   // Files and streams
        "System.Net",  // The network
        "System.Data", // A database
    ];

    public static IReadOnlyList<string> Types { get; } =
    [
        "System.Console",             // The console
        "System.Diagnostics.Process", // Another process
    ];

    public static bool Lists(TypeReference type)
    {
        var ns = TypeKinds.NamespaceOf(type);
        return Types.Contains(TypeKinds.NameOf(TypeKinds.Outermost(type)), StringComparer.Ordinal)
            || Namespaces.Any(listed => ns == listed || ns.StartsWith(listed + ".", StringComparison.Ordinal));
    }
}
