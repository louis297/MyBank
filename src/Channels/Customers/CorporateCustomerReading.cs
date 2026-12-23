using Microsoft.EntityFrameworkCore;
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
    public async Task<IReadOnlyList<CorporateCustomerReport>> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await context.CorporateCustomers.AsNoTracking()
            .OrderBy(customer => customer.CorporateCustomerId)
            .Select(customer => new CorporateCustomerReport(
                customer.CorporateCustomerId,
                customer.MadeBy,
                customer.MadeAt,
                context.LiveGivings
                    .Where(giving => giving.CorporateCustomerId == customer.CorporateCustomerId)
                    .Join(context.LiveFeeds, giving => giving.FeedId, feed => feed.FeedId, (giving, feed) => new { giving, feed })
                    .OrderBy(row => row.feed.AccountNumber)
                    .Select(row => new GivenAccount(row.feed.AccountNumber, row.feed.Currency, row.giving.GivenBy, row.giving.GivenAt))
                    .ToList()))
            .ToListAsync(cancellationToken);
    }
}
