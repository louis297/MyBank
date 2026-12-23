using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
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

    /// <summary>The account has no live feed.</summary>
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
/// module schema. A giving that has ended is none here: the new one follows it (CH10 R28). It asks no backend.
/// </summary>
public sealed class AccountGiving(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time)
{
    public async Task<GiveAccountOutcome> Give(string corporateCustomerId, string accountNumber, string operatorName, CancellationToken cancellationToken)
    {
        if (!CorporateCustomerId.TryOf(corporateCustomerId, out var id))
        {
            return GiveAccountOutcome.NotACorporateCustomerId;
        }

        if (!AccountNumber.TryOf(accountNumber, out var account))
        {
            return GiveAccountOutcome.NotAnAccountNumber;
        }

        var outcome = await contexts.Run(
            async (context, token) =>
            {
                // A corporate customer and a feed are never removed, so neither row needs a lock. A feed that is withdrawn
                // at the same time may be given still: that gives nothing (CH10 R27).
                if (!await context.CorporateCustomers.AnyAsync(customer => customer.CorporateCustomerId == id.Text, token))
                {
                    return GiveAccountOutcome.UnknownCorporateCustomer;
                }

                var feedId = await context.LiveFeeds.Where(feed => feed.AccountNumber == account.Text).Select(feed => (int?)feed.FeedId).SingleOrDefaultAsync(token);
                if (feedId is null)
                {
                    return GiveAccountOutcome.NoFeed;
                }

                // The range lock keeps a second request for the account waiting until this one has committed, so it
                // finds the row this one wrote. It is on this table and not on the feed's row, which intake locks. The seek
                // keeps the locks to this feed: a scan would wait for the giving of every other one.
                var givings = await context.CorporateCustomerAccounts
                    .FromSql($"SELECT * FROM channels.CorporateCustomerAccount WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE FeedId = {feedId}")
                    .AsNoTracking()
                    .ToListAsync(token);

                // The givings of a feed are a chain. Only the last can be live.
                var last = givings.MaxBy(giving => giving.GivingId);
                if (last is not null && !await context.HasEnded(last, token))
                {
                    return string.Equals(last.CorporateCustomerId, id.Text, StringComparison.Ordinal) ? GiveAccountOutcome.AlreadyGiven : GiveAccountOutcome.GivenToAnother;
                }

                context.CorporateCustomerAccounts.Add(new CorporateCustomerAccountRecord
                {
                    FeedId = feedId.Value,
                    CorporateCustomerId = id.Text,
                    GivenAt = time.GetUtcNow(),
                    GivenBy = operatorName,
                    Follows = last?.GivingId,
                });
                await context.SaveChangesAsync(token);
                return GiveAccountOutcome.Given;
            },
            cancellationToken);

        return outcome is UseCaseOutcome<GiveAccountOutcome>.Done done ? done.Value : GiveAccountOutcome.TryAgainLater;
    }
}
