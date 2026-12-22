using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Customers;

/// <summary>What giving an account to a corporate customer answered (CH3 R10).</summary>
public enum GiveAccountOutcome
{
    /// <summary>The feed was given to nobody, and now is given to the corporate customer.</summary>
    Given,

    /// <summary>The feed is given to this corporate customer. Nothing changed.</summary>
    AlreadyGiven,

    /// <summary>The feed is given to another corporate customer. Nothing changed.</summary>
    GivenToAnother,

    /// <summary>The account has no feed.</summary>
    NoFeed,

    /// <summary>No corporate customer has the id.</summary>
    UnknownCorporateCustomer,

    /// <summary>The text is no corporate customer id. Nothing was read.</summary>
    NotACorporateCustomerId,

    /// <summary>The text is no account number. Nothing was read.</summary>
    NotAnAccountNumber,

    /// <summary>The store did not grant a lock in three runs (CH2 R9).</summary>
    TryAgainLater,
}

/// <summary>
/// The use case that gives an account to a corporate customer (CH3 R8 and R10), in one transaction of the channels
/// module schema. It asks no backend.
/// </summary>
public sealed class AccountGiving(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time)
{
    public Task<GiveAccountOutcome> Give(string corporateCustomerId, string accountNumber, string operatorName, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts} {time}");
}
