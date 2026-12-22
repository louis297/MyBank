using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Customers;

/// <summary>What making a corporate customer answered (CH3 R9).</summary>
public enum MakeCorporateCustomerOutcome
{
    /// <summary>No corporate customer had the id, and now one has.</summary>
    Made,

    /// <summary>A corporate customer has the id. Nothing changed.</summary>
    AlreadyThere,

    /// <summary>The text is no corporate customer id. Nothing was read.</summary>
    NotACorporateCustomerId,

    /// <summary>The store did not grant a lock in three runs (CH2 R9).</summary>
    TryAgainLater,
}

/// <summary>The use case that makes a corporate customer (CH3 R9), in one transaction of the channels module schema.</summary>
public sealed class CorporateCustomerMaking(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time)
{
    public Task<MakeCorporateCustomerOutcome> Make(string corporateCustomerId, string operatorName, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts} {time}");
}
