using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Postings;

/// <summary>
/// The read of the lines of every account, added up (CL6 R6, ADR 0001 point 20). It takes no lock and changes nothing. It does not ask
/// whether an account exists, or which GL account it stands under.
/// </summary>
public sealed class AccountTotalsReading
{
    /// <summary>
    /// One entry for each account and GL account that some line names together, by the account ids and then by the GL account numbers. It is
    /// read in one statement, over every line that has been recorded.
    /// </summary>
    /// <param name="transaction">A module transaction. In a picture the read is part of it.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<IReadOnlyList<AccountTotal>> Read(ModuleTransaction transaction, CancellationToken cancellationToken) => throw new NotImplementedException();
}
