using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Feeds;

/// <summary>
/// The read by which a caller reaches an account (CH3 R17): the account's feed, when it has one that is given to the
/// caller. The feed route, the payment route (CH4 R12) and the return route (CH6 R9) all begin with it.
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

    /// <summary>
    /// The booking reference that an entry of the account's feed carries, or null when the feed has no such entry, when the bank
    /// has not given the entry out, or when it carries none (CH6 R10). It looks at nothing else of the entry.
    /// </summary>
    public async Task<BookingReference?> BookingOf(AccountNumber account, string entryId, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var reference = await (
                from feed in context.Feeds
                join entry in context.StatementEntries on feed.FeedId equals entry.FeedId
                where feed.AccountNumber == account.Text && entry.EntryId == entryId && entry.SequenceNumber <= feed.ServingLimit
                select entry.BookingReference)
            .SingleOrDefaultAsync(cancellationToken);
        return reference is null ? null : BookingReference.Of(reference);
    }

    /// <summary>The feed of the caller's account, or null. The caller is the name of the credential that the request presented (CH3 R11).</summary>
    internal static Task<FeedRecord?> FeedOf(ChannelsDbContext context, string caller, AccountNumber account, CancellationToken cancellationToken) => (
            from feed in context.Feeds.AsNoTracking()
            join given in context.CorporateCustomerAccounts on feed.FeedId equals given.FeedId
            where feed.AccountNumber == account.Text && given.CorporateCustomerId == caller
            select feed)
        .SingleOrDefaultAsync(cancellationToken);
}
