using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Intake;

/// <summary>What confirming a business date answered (CH10 R34).</summary>
public abstract record ConfirmBusinessDateOutcome
{
    private ConfirmBusinessDateOutcome()
    {
    }

    /// <summary>The date is accepted, and the jump to it has ended.</summary>
    public sealed record Confirmed : ConfirmBusinessDateOutcome;

    /// <summary>The date is an accepted business date. Nothing changed.</summary>
    public sealed record AlreadyAccepted : ConfirmBusinessDateOutcome;

    /// <summary>The bank is not held at the date. It is held at another one, or at none.</summary>
    public sealed record NotHeld(BusinessDate? HeldAt) : ConfirmBusinessDateOutcome;

    /// <summary>The text is no date. Nothing was read.</summary>
    public sealed record NotADate : ConfirmBusinessDateOutcome;

    /// <summary>The lock was not free in five seconds, or the store did not grant one in three runs (CH2 R9).</summary>
    public sealed record TryAgainLater : ConfirmBusinessDateOutcome;
}

/// <summary>
/// The use case by which an operator says that a business date the bank is held at is right (CH10 R34), in one transaction of
/// the channels module schema, under the lock of <see cref="BusinessDateTaking"/>. It asks no backend.
/// </summary>
public sealed class BusinessDateConfirming(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<BusinessDateConfirming> logger)
{
    /// <summary>How long it waits at most for a tick that decides at the same time.</summary>
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    public async Task<ConfirmBusinessDateOutcome> Confirm(string businessDate, string operatorName, CancellationToken cancellationToken)
    {
        if (!BusinessDateText.TryRead(businessDate, out var date))
        {
            return new ConfirmBusinessDateOutcome.NotADate();
        }

        var ran = await contexts.Run((context, token) => ReadAndWrite(context, date.Value, operatorName, token), cancellationToken);
        var outcome = ran is UseCaseOutcome<ConfirmBusinessDateOutcome>.Done done ? done.Value : new ConfirmBusinessDateOutcome.TryAgainLater();
        switch (outcome)
        {
            case ConfirmBusinessDateOutcome.Confirmed:
                logger.LogInformation("{Operator} confirmed the business date {BusinessDate}. The jump to it has ended.", operatorName, date.Value);
                break;
            case ConfirmBusinessDateOutcome.TryAgainLater:
                logger.LogWarning("The business date {BusinessDate} could not be confirmed now.", date.Value);
                break;
        }

        return outcome;
    }

    private async Task<ConfirmBusinessDateOutcome> ReadAndWrite(ChannelsDbContext context, BusinessDate date, string operatorName, CancellationToken cancellationToken)
    {
        if (!await TransactionLock.TryTake(context, BusinessDateTaking.LockName, Wait, cancellationToken))
        {
            return new ConfirmBusinessDateOutcome.TryAgainLater();
        }

        if (await context.AcceptedBusinessDates.AnyAsync(row => row.BusinessDate == date, cancellationToken))
        {
            return new ConfirmBusinessDateOutcome.AlreadyAccepted();
        }

        var open = await context.OpenJump(cancellationToken);
        if (open is null || open.ToDate != date)
        {
            return new ConfirmBusinessDateOutcome.NotHeld(open?.ToDate);
        }

        var now = time.GetUtcNow();
        context.AcceptedBusinessDates.Add(new AcceptedBusinessDateRecord { BusinessDate = date, AcceptedAt = now, ConfirmedBy = operatorName });
        open.EndedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        return new ConfirmBusinessDateOutcome.Confirmed();
    }
}
