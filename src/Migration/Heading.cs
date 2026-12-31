using System.Globalization;
using MyBank.Migration.Domain;

namespace MyBank.Migration;

/// <summary>MG5 R21: what a load says of its package first.</summary>
internal static class Heading
{
    public static IReadOnlyList<string> Of(Package package) =>
    [
        $"package {package.Name}",
        string.Create(CultureInfo.InvariantCulture, $"batch {package.Batch.Value}"),
        $"as-at {package.AsAt}",
        $"business-date {package.LoadedOn}",
    ];
}
