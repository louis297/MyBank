using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Plans;

/// <summary>
/// MG8 R16: the one reader of the plans of a parallel run: a folder that holds one file <c>yyyy-MM-dd.txt</c> for each date from the day after <c>asAt</c> to a last
/// one, and nothing else.
/// </summary>
internal sealed class PlansReading(IAccountNumberRule accountNumbers)
{
    /// <summary>Reads the plans whole. Throws <see cref="RunRefused"/> at the first thing that is not as R9 and R16 say.</summary>
    public Task<PlansOfARun> Read(string folder, BusinessDate asAt, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{accountNumbers}");
}
