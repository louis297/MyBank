using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.WriteOffs;
using MyBank.Platform;

namespace MyBank.Core.Interest.Reads;

/// <summary>A page of the interest write-offs of an account (PE6 R23).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="WriteOffs">The interest write-offs, in the order of their ids.</param>
/// <param name="More">Whether the account has one with a higher id than the last of the page.</param>
public sealed record InterestWriteOffPage(AccountNumber Number, IReadOnlyList<InterestWriteOff> WriteOffs, bool More);

/// <summary>
/// The read of the interest write-offs of an account, in pages (PE6 R23). It takes no lock, changes nothing, and is answered whatever the state of the business
/// date.
/// </summary>
public sealed class InterestWriteOffsReading
{
    public InterestWriteOffsReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
    {
    }

    /// <summary>The interest write-offs of the account with a higher id than the one given, 100 at most, or null when no account has the number.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="after">The interest write-off id to read after, or 0 to read from the first.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<InterestWriteOffPage?> Read(AccountNumber account, long after, CancellationToken cancellationToken) => throw new NotImplementedException();
}
