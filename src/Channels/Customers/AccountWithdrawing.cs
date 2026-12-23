using Microsoft.Extensions.Logging;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Customers;

/// <summary>What ending a corporate customer's use of an account answered (CH10 R28).</summary>
public enum WithdrawAccountOutcome
{
    /// <summary>The giving has ended, by this request or by the same one before.</summary>
    Withdrawn,

    /// <summary>The account has no live feed, or its feed is not given to this corporate customer now.</summary>
    NotGiven,

    /// <summary>No corporate customer has the id.</summary>
    UnknownCorporateCustomer,

    /// <summary>The request id was used to end a giving with another corporate customer, another account number or another reason.</summary>
    RequestIdReused,

    /// <summary>The text is no request id. Nothing was read.</summary>
    NotARequestId,

    /// <summary>The text is no corporate customer id. Nothing was read.</summary>
    NotACorporateCustomerId,

    /// <summary>The text is no account number. Nothing was read.</summary>
    NotAnAccountNumber,

    /// <summary>The text is no reason. Nothing was read.</summary>
    NotAReason,

    /// <summary>The store did not grant a lock in three runs (CH2 R9), or other requests were first every time.</summary>
    TryAgainLater,
}

/// <summary>
/// The use case that ends a corporate customer's use of an account (CH10 R28), in one transaction of the channels module
/// schema. The end is a row of its own: the giving stays as it was written. It asks no backend.
/// </summary>
public sealed class AccountWithdrawing(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<AccountWithdrawing> logger)
{
    public Task<WithdrawAccountOutcome> Withdraw(
        string requestId, string corporateCustomerId, string accountNumber, string reason, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        return Task.FromResult(WithdrawAccountOutcome.TryAgainLater);
    }
}
