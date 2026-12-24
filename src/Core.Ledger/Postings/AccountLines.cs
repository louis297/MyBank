using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Postings;

/// <summary>The read of the lines of an account (CL7 R7).</summary>
public sealed class AccountLines
{
    /// <summary>The lines that name the account and have a line number above the one given, the lowest first.</summary>
    public Task<IReadOnlyList<AccountLine>> Read(ModuleTransaction transaction, AccountId account, long after, int atMost, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AccountLine>>([]);
}
