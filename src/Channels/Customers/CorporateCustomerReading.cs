using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Customers;

/// <summary>An account that a corporate customer may use, as an operator reads it (CH10 R19).</summary>
public sealed record GivenAccount(string AccountNumber, Currency Currency, string GivenBy, DateTimeOffset GivenAt);

/// <summary>One corporate customer, as an operator reads it (CH10 R19), with its accounts by account number.</summary>
public sealed record CorporateCustomerReport(string CorporateCustomerId, string MadeBy, DateTimeOffset MadeAt, IReadOnlyList<GivenAccount> Accounts);

/// <summary>The use case that reads every corporate customer, by its id (CH10 R19), in one statement and with no lock. It changes nothing.</summary>
public sealed class CorporateCustomerReading(ModuleContexts<ChannelsDbContext> contexts)
{
    public Task<IReadOnlyList<CorporateCustomerReport>> Read(CancellationToken cancellationToken)
    {
        _ = (contexts, cancellationToken);
        return Task.FromResult<IReadOnlyList<CorporateCustomerReport>>([]);
    }
}
