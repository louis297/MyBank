using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Feeds;

/// <summary>
/// The read by which a caller reaches an account (CH3 R17): the account's feed, when it has one that is given to the
/// caller. The feed route and the payment route (CH4 R12) both begin with it.
/// </summary>
public sealed class AccountReading(ModuleContexts<ChannelsDbContext> contexts)
{
    /// <summary>
    /// The currency of the caller's account, or null when the caller may not use the account or it has no feed: it does
    /// not say which. A stopped feed changes nothing here.
    /// </summary>
    public async Task<Currency?> CurrencyOf(string caller, AccountNumber account, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return (await FeedOf(context, caller, account, cancellationToken))?.Currency;
    }

    /// <summary>The feed of the caller's account, or null. The caller is the name of the credential that the request presented (CH3 R11).</summary>
    internal static Task<FeedRecord?> FeedOf(ChannelsDbContext context, string caller, AccountNumber account, CancellationToken cancellationToken) => (
            from feed in context.Feeds.AsNoTracking()
            join given in context.CorporateCustomerAccounts on feed.FeedId equals given.FeedId
            where feed.AccountNumber == account.Text && given.CorporateCustomerId == caller
            select feed)
        .SingleOrDefaultAsync(cancellationToken);
}
