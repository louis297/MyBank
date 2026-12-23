using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Payments.Domain;
using MyBank.Platform;

namespace MyBank.Channels.Feeds;

/// <summary>What withdrawing a feed answered (CH10 R25).</summary>
public enum WithdrawFeedOutcome
{
    /// <summary>The account's live feed is withdrawn, by this request or by the same one before.</summary>
    Withdrawn,

    /// <summary>The account has no live feed.</summary>
    NoFeed,

    /// <summary>The feed has agreed with the backend, and is for good.</summary>
    HasAgreed,

    /// <summary>The request id was used to withdraw a feed with another account number or another reason.</summary>
    RequestIdReused,

    /// <summary>The text is no request id. Nothing was read.</summary>
    NotARequestId,

    /// <summary>The text is no account number. Nothing was read.</summary>
    NotAnAccountNumber,

    /// <summary>The text is no reason. Nothing was read.</summary>
    NotAReason,

    /// <summary>The store did not grant a lock in three runs (CH2 R9), or other requests were first every time.</summary>
    TryAgainLater,
}

/// <summary>
/// The use case that withdraws an account's live feed (CH10 R24 and R25), in one transaction of the channels module schema.
/// Only a feed that never agreed with the backend can be withdrawn: nothing of it was ever served. It asks no backend.
/// </summary>
public sealed class FeedWithdrawing(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<FeedWithdrawing> logger)
{
    public async Task<WithdrawFeedOutcome> Withdraw(string requestId, string accountNumber, string reason, string operatorName, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(requestId, out var request))
        {
            return WithdrawFeedOutcome.NotARequestId;
        }

        if (!AccountNumber.TryOf(accountNumber, out var account))
        {
            return WithdrawFeedOutcome.NotAnAccountNumber;
        }

        if (!WithdrawalReason.Is(reason))
        {
            return WithdrawFeedOutcome.NotAReason;
        }

        var ran = await contexts.RecordOnce((context, token) => ReadAndWrite(context, request, account, reason, operatorName, token), cancellationToken);
        var (outcome, wrote) = ran is UseCaseOutcome<(WithdrawFeedOutcome, int?)>.Done done ? done.Value : (WithdrawFeedOutcome.TryAgainLater, null);
        switch (outcome)
        {
            case WithdrawFeedOutcome.Withdrawn when wrote is { } feedId:
                logger.LogInformation("{Operator} withdrew the feed {FeedId} of {Account}, by the request {RequestId}.", operatorName, feedId, account.Text, request.Text);
                break;
            case WithdrawFeedOutcome.RequestIdReused:
                logger.LogWarning(
                    "{Operator} sent the request id {RequestId} again, to withdraw the feed of {Account}. It withdrew a feed with other content.",
                    operatorName, request.Text, account.Text);
                break;
            case WithdrawFeedOutcome.TryAgainLater:
                logger.LogWarning("The feed of {Account} could not be withdrawn now, for the request {RequestId}.", account.Text, request.Text);
                break;
        }

        return outcome;
    }

    /// <summary>The answer, and the feed that this transaction withdrew, when it withdrew one.</summary>
    private async Task<(WithdrawFeedOutcome Outcome, int? Wrote)> ReadAndWrite(
        ChannelsDbContext context, RequestId request, AccountNumber account, string reason, string operatorName, CancellationToken cancellationToken)
    {
        // The lock that every transaction of intake takes on the feed's row (CH2 R31): one of the two goes first. The request id
        // is read under it, so of two repeats at once the second finds what the first wrote.
        var feeds = await context.Feeds
            .FromSql($"SELECT * FROM channels.Feed WITH (UPDLOCK, FORCESEEK) WHERE AccountNumber = {account.Text}")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var before = await context.FeedWithdrawals.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Text, cancellationToken);
        if (before is not null)
        {
            var same = string.Equals(before.AccountNumber, account.Text, StringComparison.Ordinal) && string.Equals(before.Reason, reason, StringComparison.Ordinal);
            return (same ? WithdrawFeedOutcome.Withdrawn : WithdrawFeedOutcome.RequestIdReused, null);
        }

        // The feeds of an account are a chain. Only the last can be live.
        if (feeds.MaxBy(feed => feed.FeedId) is not { } last || await context.IsWithdrawn(last, cancellationToken))
        {
            return (WithdrawFeedOutcome.NoFeed, null);
        }

        if (last.LastAgreedCheckAt is not null)
        {
            return (WithdrawFeedOutcome.HasAgreed, null);
        }

        context.FeedWithdrawals.Add(new FeedWithdrawalRecord
        {
            FeedId = last.FeedId,
            AccountNumber = account.Text,
            RequestId = request.Text,
            Reason = reason,
            WithdrawnAt = time.GetUtcNow(),
            WithdrawnBy = operatorName,
        });
        await context.SaveChangesAsync(cancellationToken);
        return (WithdrawFeedOutcome.Withdrawn, last.FeedId);
    }
}
