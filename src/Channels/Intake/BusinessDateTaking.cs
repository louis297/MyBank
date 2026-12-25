using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Intake;

/// <summary>
/// What a tick of intake does with the business date that the backend gave (CH10 R31 to R33), before any run starts: it takes
/// the date as right, or holds the bank at a jump. One transaction of the channels module schema decides, under a lock. A worker
/// has one of these, which remembers the jump that it has told of: it tells once of a jump that it finds, whoever wrote it (CH11 R16).
/// </summary>
public sealed class BusinessDateTaking(
    ModuleContexts<ChannelsDbContext> contexts, IntakeSettings settings, TimeProvider time, ILogger<BusinessDateTaking> logger, IMeterFactory meters)
{
    /// <summary>The counter of the jumps that the bank met.</summary>
    public const string JumpsCounter = "mybank.channels.business_date.jumps";

    /// <summary>The name of the application lock under which the bank decides about a business date (R32).</summary>
    public const string LockName = "MyBank.Channels.BusinessDate";

    private readonly Counter<long> _jumps =
        meters.Create(FeedAlerts.MeterName).CreateCounter<long>(JumpsCounter, description: "Jumps of the backend's business date.");

    /// <summary>The jump that this worker has told of last. The ticks of a worker follow one another, and no id is used twice.</summary>
    private int? _told;

    /// <summary>The business date for the runs of the tick, or null when they get none: the bank is held at a jump, or could not decide now.</summary>
    public async Task<BusinessDate?> Take(BusinessDate given, CancellationToken cancellationToken)
    {
        UseCaseOutcome<Decision> outcome;
        try
        {
            outcome = await contexts.Run((context, token) => Decide(context, given, token), cancellationToken);
        }
        // A failure is logged also once the tick was cancelled. Only the cancellation itself is not one.
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(error, "Intake could not decide about the business date {BusinessDate}. No date ends in this tick.", given);
            return null;
        }

        switch (outcome is UseCaseOutcome<Decision>.Done done ? done.Value : new Decision.NotNow())
        {
            case Decision.Taken { Ended: { } ended }:
                logger.LogInformation(
                    "The backend's business date is {BusinessDate}, which the bank takes as right. The jump from {FromDate} to {ToDate} has ended.",
                    given, ended.FromDate, ended.ToDate);
                return given;

            case Decision.Taken:
                return given;

            case Decision.Jumped jumped:
                logger.LogError(
                    "The backend's business date jumped from {FromDate} to {ToDate}, by more than {Limit} days. No date ends until an operator confirms it, or it is back.",
                    jumped.From, given, settings.BusinessDateJumpLimit);
                _told = jumped.JumpId;
                _jumps.Add(1);
                return null;

            case Decision.StillHeld still when still.JumpId != _told:
                logger.LogError(
                    "The bank is held at the backend's business date {ToDate}, which jumped from {FromDate}, by more than {Limit} days. No date ends until an operator confirms it, or it is back.",
                    given, still.From, settings.BusinessDateJumpLimit);
                _told = still.JumpId;
                return null;

            case Decision.StillHeld still:
                logger.LogWarning("The bank is still held at the backend's business date {ToDate}, which jumped from {FromDate}. No date ends in this tick.", given, still.From);
                return null;

            default:
                logger.LogWarning("Intake was not granted the lock to decide about the business date {BusinessDate}. No date ends in this tick.", given);
                return null;
        }
    }

    private async Task<Decision> Decide(ChannelsDbContext context, BusinessDate given, CancellationToken cancellationToken)
    {
        if (!await TransactionLock.TryTake(context, LockName, TimeSpan.Zero, cancellationToken))
        {
            return new Decision.NotNow();
        }

        var before = await context.AcceptedBusinessDates.AsNoTracking()
            .Where(row => row.BusinessDate <= given)
            .OrderByDescending(row => row.BusinessDate)
            .Select(row => row.BusinessDate)
            .Take(1)
            .ToListAsync(cancellationToken);
        var open = await context.OpenJump(cancellationToken);
        var now = time.GetUtcNow();
        if (BusinessDateJump.From(before, given, settings.BusinessDateJumpLimit) is not { } from)
        {
            if (!before.Contains(given))
            {
                context.AcceptedBusinessDates.Add(new AcceptedBusinessDateRecord { BusinessDate = given, AcceptedAt = now });
            }

            if (open is not null)
            {
                open.EndedAt = now;
            }

            await context.SaveChangesAsync(cancellationToken);
            return new Decision.Taken(open);
        }

        if (open is not null)
        {
            if (open.ToDate == given)
            {
                return new Decision.StillHeld(open.JumpId, open.FromDate);
            }

            // At most one jump is open, and a key keeps it so: this one ends before the next is written.
            open.EndedAt = now;
            await context.SaveChangesAsync(cancellationToken);
        }

        var jump = new BusinessDateJumpRecord { FromDate = from, ToDate = given, SeenAt = now };
        context.BusinessDateJumps.Add(jump);
        await context.SaveChangesAsync(cancellationToken);
        return new Decision.Jumped(jump.JumpId, from);
    }

    /// <summary>What the transaction decided about the date.</summary>
    private abstract record Decision
    {
        /// <summary>The bank takes it as right. The jump that this ended, when one was open.</summary>
        public sealed record Taken(BusinessDateJumpRecord? Ended) : Decision;

        /// <summary>It is a jump, and the bank meets it now.</summary>
        public sealed record Jumped(int JumpId, BusinessDate From) : Decision;

        /// <summary>It is the jump that the bank is held at.</summary>
        public sealed record StillHeld(int JumpId, BusinessDate From) : Decision;

        /// <summary>The lock was not free.</summary>
        public sealed record NotNow : Decision;
    }
}
