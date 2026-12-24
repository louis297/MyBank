using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Chart;

/// <summary>
/// The trial balance (CL6 R4, ADR 0008 points 38 and 39). The ledger keeps no figure for it: each answer is added up from the posting lines.
/// It takes no lock and changes nothing, and all that it gives is of one moment.
/// </summary>
public sealed class TrialBalanceReading(ModuleTransactions transactions)
{
    /// <summary>The trial balance as the books stand, over every line that has been recorded, in a picture of its own.</summary>
    public Task<TrialBalance> AsTheBooksStand(CancellationToken cancellationToken) => transactions.Picture(AsTheBooksStand, cancellationToken);

    /// <summary>The trial balance as the books stand, as part of a picture.</summary>
    /// <param name="picture">The module transaction of the picture (CL7 R1).</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<TrialBalance> AsTheBooksStand(ModuleTransaction picture, CancellationToken cancellationToken) => throw new NotImplementedException();
}
