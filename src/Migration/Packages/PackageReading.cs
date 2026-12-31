using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Migration.Domain;

namespace MyBank.Migration.Packages;

/// <summary>
/// The one reader of a package (MG5 R5 to R8), with the two rules that the core is composed with. It writes nothing, and finds before the first page is asked for
/// what the core would refuse page by page.
/// </summary>
internal sealed class PackageReading(IAccountNumberRule accountNumbers, ITaxRule tax)
{
    /// <summary>Reads a package whole. Throws <see cref="PackageRefused"/> at the first thing that is not as the form says, or that the core would not take.</summary>
    /// <param name="folder">The folder of the package.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public Task<Package> Read(string folder, CancellationToken cancellationToken) => throw new NotImplementedException($"Not built yet, for {accountNumbers} and {tax}.");
}
