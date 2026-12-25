using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Store;
using MyBank.Platform;

namespace MyBank.Core.Interest.Reads;

/// <summary>A page of the interest payments of an account (PE2 R29).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Payments">The interest payments, in the order of their ids.</param>
/// <param name="More">Whether the account has one with a higher id than the last of the page.</param>
public sealed record InterestPaymentPage(AccountNumber Number, IReadOnlyList<InterestPayment> Payments, bool More);

/// <summary>
/// The read of the interest payments of an account, in pages (PE2 R29). It takes no lock, changes nothing, and is answered whatever the state of the business
/// date.
/// </summary>
public sealed class InterestPaymentsReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
{
    /// <summary>The interest payments of the account with a higher id than the one given, 100 at most, or null when no account has the number.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="after">The interest payment id to read after, or 0 to read from the first.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<InterestPaymentPage?> Read(AccountNumber account, long after, CancellationToken cancellationToken) => throw new NotImplementedException($"{contexts} {accounts}");
}
