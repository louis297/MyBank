using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Feeds;

/// <summary>What starting a feed answered (CH2 R28).</summary>
public enum StartFeedOutcome
{
    /// <summary>The account had no live feed, and now has one.</summary>
    Started,

    /// <summary>The account has a feed in the same currency. Nothing changed.</summary>
    AlreadyStarted,

    /// <summary>The account has a feed in another currency. Nothing changed.</summary>
    CurrencyDiffers,

    /// <summary>The text is no account number. Nothing was read.</summary>
    NotAnAccountNumber,

    /// <summary>The code is no currency the bank knows. Nothing was read.</summary>
    NotACurrency,

    /// <summary>The store did not grant a lock in three runs (R9).</summary>
    TryAgainLater,
}

/// <summary>
/// The use case that starts a feed for an account number and a currency (CH2 R27 and R28), in one transaction of the
/// channels module schema. A feed that is withdrawn is no feed here: the new one replaces it (CH10 R26). It asks no backend:
/// intake finds out whether the backend has the account.
/// </summary>
public sealed class FeedStarting(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time)
{
    public async Task<StartFeedOutcome> Start(string accountNumber, string currency, string operatorName, CancellationToken cancellationToken)
    {
        if (!AccountNumber.TryOf(accountNumber, out var account))
        {
            return StartFeedOutcome.NotAnAccountNumber;
        }

        if (!Currency.TryFromCode(currency, out var feedCurrency))
        {
            return StartFeedOutcome.NotACurrency;
        }

        var outcome = await contexts.Run(
            async (context, token) =>
            {
                // The range lock keeps a second request for the account waiting until this one has committed, so it
                // finds the feed this one wrote and is answered as a repeat. The seek keeps the locks to this account: a
                // scan would wait for the feed's row of every other one, which intake locks.
                var feeds = await context.Feeds
                    .FromSql($"SELECT * FROM channels.Feed WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE AccountNumber = {account.Text}")
                    .AsNoTracking()
                    .ToListAsync(token);

                // The feeds of an account are a chain. Only the last can be live.
                var last = feeds.MaxBy(feed => feed.FeedId);
                if (last is not null && !await context.IsWithdrawn(last, token))
                {
                    return last.Currency.Equals(feedCurrency) ? StartFeedOutcome.AlreadyStarted : StartFeedOutcome.CurrencyDiffers;
                }

                context.Feeds.Add(new FeedRecord
                {
                    AccountNumber = account.Text,
                    Currency = feedCurrency,
                    StartedAt = time.GetUtcNow(),
                    StartedBy = operatorName,
                    LastStatementBalance = Money.Zero(feedCurrency),
                    Replaces = last?.FeedId,
                });
                await context.SaveChangesAsync(token);
                return StartFeedOutcome.Started;
            },
            cancellationToken);

        return outcome is UseCaseOutcome<StartFeedOutcome>.Done done ? done.Value : StartFeedOutcome.TryAgainLater;
    }
}
