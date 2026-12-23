using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Payments.Domain;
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
    public async Task<WithdrawAccountOutcome> Withdraw(
        string requestId, string corporateCustomerId, string accountNumber, string reason, string operatorName, CancellationToken cancellationToken)
    {
        if (!CorporateCustomerId.TryOf(corporateCustomerId, out var customer))
        {
            return WithdrawAccountOutcome.NotACorporateCustomerId;
        }

        if (!RequestId.TryOf(requestId, out var request))
        {
            return WithdrawAccountOutcome.NotARequestId;
        }

        if (!AccountNumber.TryOf(accountNumber, out var account))
        {
            return WithdrawAccountOutcome.NotAnAccountNumber;
        }

        if (!WithdrawalReason.Is(reason))
        {
            return WithdrawAccountOutcome.NotAReason;
        }

        var ran = await contexts.RecordOnce((context, token) => ReadAndWrite(context, request, customer, account, reason, operatorName, token), cancellationToken);
        var (outcome, wrote) = ran is UseCaseOutcome<(WithdrawAccountOutcome, bool)>.Done done ? done.Value : (WithdrawAccountOutcome.TryAgainLater, false);
        switch (outcome)
        {
            case WithdrawAccountOutcome.Withdrawn when wrote:
                logger.LogInformation(
                    "{Operator} ended the use of {Account} by {CorporateCustomerId}, by the request {RequestId}.", operatorName, account.Text, customer.Text, request.Text);
                break;
            case WithdrawAccountOutcome.RequestIdReused:
                logger.LogWarning(
                    "{Operator} sent the request id {RequestId} again, to end the use of {Account} by {CorporateCustomerId}. It ended a use with other content.",
                    operatorName, request.Text, account.Text, customer.Text);
                break;
            case WithdrawAccountOutcome.TryAgainLater:
                logger.LogWarning(
                    "The use of {Account} by {CorporateCustomerId} could not be ended now, for the request {RequestId}.", account.Text, customer.Text, request.Text);
                break;
        }

        return outcome;
    }

    /// <summary>The answer, and whether this transaction wrote the end.</summary>
    private async Task<(WithdrawAccountOutcome Outcome, bool Wrote)> ReadAndWrite(
        ChannelsDbContext context, RequestId request, CorporateCustomerId customer, AccountNumber account, string reason, string operatorName, CancellationToken cancellationToken)
    {
        // The lock of a giving (CH3 R10). The request id is read under it, so of two repeats at once the second finds what the
        // first wrote.
        var feedId = await context.LiveFeeds.Where(feed => feed.AccountNumber == account.Text).Select(feed => (int?)feed.FeedId).SingleOrDefaultAsync(cancellationToken);
        var givings = await context.CorporateCustomerAccounts
            .FromSql($"SELECT * FROM channels.CorporateCustomerAccount WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE FeedId = {feedId}")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var before = await (
                from end in context.AccountWithdrawals
                join giving in context.CorporateCustomerAccounts on end.GivingId equals giving.GivingId
                join feed in context.Feeds on end.FeedId equals feed.FeedId
                where end.RequestId == request.Text
                select new { giving.CorporateCustomerId, feed.AccountNumber, end.Reason })
            .SingleOrDefaultAsync(cancellationToken);
        if (before is not null)
        {
            var same = before.Equals(new { CorporateCustomerId = customer.Text, AccountNumber = account.Text, Reason = reason });
            return (same ? WithdrawAccountOutcome.Withdrawn : WithdrawAccountOutcome.RequestIdReused, false);
        }

        // A corporate customer is never removed, so its row needs no lock.
        if (!await context.CorporateCustomers.AnyAsync(row => row.CorporateCustomerId == customer.Text, cancellationToken))
        {
            return (WithdrawAccountOutcome.UnknownCorporateCustomer, false);
        }

        // The givings of a feed are a chain. Only the last can be live.
        if (givings.MaxBy(giving => giving.GivingId) is not { } last
            || !string.Equals(last.CorporateCustomerId, customer.Text, StringComparison.Ordinal)
            || await context.HasEnded(last, cancellationToken))
        {
            return (WithdrawAccountOutcome.NotGiven, false);
        }

        context.AccountWithdrawals.Add(new AccountWithdrawalRecord
        {
            GivingId = last.GivingId,
            FeedId = last.FeedId,
            RequestId = request.Text,
            Reason = reason,
            WithdrawnAt = time.GetUtcNow(),
            WithdrawnBy = operatorName,
        });
        await context.SaveChangesAsync(cancellationToken);
        return (WithdrawAccountOutcome.Withdrawn, true);
    }
}
