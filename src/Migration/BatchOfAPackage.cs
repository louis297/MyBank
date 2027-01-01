using MyBank.Core.Ledger.Domain;
using MyBank.Migration.Domain;

namespace MyBank.Migration;

/// <summary>MG5 R25, and MG8 R16 and R23: whether the core took a package on, whole, by the record of its batch.</summary>
internal static class BatchOfAPackage
{
    /// <summary>Why the core does not hold the package, or null when it does.</summary>
    /// <param name="package">The package.</param>
    /// <param name="batch">The record of its batch number, or null when the core has none.</param>
    public static string? WhyNot(Package package, Batch? batch) => batch switch
    {
        null => $"batch {package.Batch.Value}: it was never begun in this core. Load the package first.",
        _ when batch.Package.Value != package.Name => $"batch {package.Batch.Value}: it was begun with another package.",
        { Ended: null } => $"batch {package.Batch.Value}: it was begun and has not ended. Load the package again, to its end.",
        _ => null,
    };
}
