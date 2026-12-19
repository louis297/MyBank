using System.Reflection;

namespace MyBank.Architecture.Tests;

/// <summary>
/// Where the build put the assembly of each project under src/ (SK4 R2): a map from the project file's path
/// from the repository root, written with '/', to the full path of its assembly.
/// </summary>
public static class AssemblyRecord
{
    private const string Prefix = "project:";

    /// <summary>
    /// The record the build wrote into this test assembly, as metadata "project:&lt;project file&gt;" whose value
    /// is the assembly's full path.
    /// </summary>
    public static IReadOnlyDictionary<string, string> FromTestAssembly(string root) =>
        typeof(AssemblyRecord).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(attribute => attribute.Key.StartsWith(Prefix, StringComparison.Ordinal) && attribute.Value is not null)
            .ToDictionary(
                attribute => RepositoryPaths.Relative(root, attribute.Key[Prefix.Length..]),
                attribute => attribute.Value!,
                StringComparer.Ordinal);
}
