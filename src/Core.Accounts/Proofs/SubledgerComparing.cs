using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>
/// The comparison of the subledger with the GL (CL6 R7 and R8, ADR 0008 points 36 and 40). It takes no lock and changes nothing, and is
/// answered whatever the state of the business date. It is of the books as they stand: there is no kept balance for a past date. What it
/// needs of the ledger it reads through the ledger, in the same picture as its own tables.
/// </summary>
public sealed class SubledgerComparing(ModuleTransactions transactions, TrialBalanceReading trialBalances, AccountTotalsReading totals)
{
    /// <summary>The comparison in a picture of its own.</summary>
    public Task<SubledgerComparison> Compare(CancellationToken cancellationToken) => transactions.Picture(Compare, cancellationToken);

    /// <summary>The comparison in a picture of its caller, as part of it.</summary>
    public Task<SubledgerComparison> Compare(ModuleTransaction picture, CancellationToken cancellationToken) => throw new NotImplementedException($"{trialBalances} {totals}");
}
