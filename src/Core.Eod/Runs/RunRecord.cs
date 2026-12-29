using Microsoft.EntityFrameworkCore;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Runs;

/// <summary>What a write of the record gave (PE3 R12).</summary>
public abstract record RecordStepOutcome
{
    private RecordStepOutcome()
    {
    }

    /// <summary>The row is written.</summary>
    public sealed record Recorded : RecordStepOutcome;

    /// <summary>The row was there before, and stays as it is.</summary>
    public sealed record AlreadyRecorded : RecordStepOutcome;

    /// <summary>The business date is not closing. Nothing is written.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : RecordStepOutcome;

    /// <summary>The store did not grant its locks. Nothing is written.</summary>
    public sealed record TryAgainLater : RecordStepOutcome;
}

/// <summary>
/// The record of the runs (PE3 R12): for each business date and each step, that it began and that it ended, each written once, in a module
/// transaction of its own that takes the closing date and writes nothing else. Nothing but Core.Eod reads or writes it.
/// </summary>
public sealed class RunRecord(ModuleTransactions transactions, ModuleContexts<EodDbContext> contexts, TimeProvider time)
{
    /// <summary>The steps that began for the business date, in the order of their step ids, each with whether it has ended. They are read in one statement.</summary>
    public async Task<IReadOnlyList<BegunStep>> Of(BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var rows = await context.StepsBegun.AsNoTracking()
            .Where(begun => begun.BusinessDate == date)
            .OrderBy(begun => begun.EodStepId)
            .Select(begun => new { begun.Step, HasEnded = context.StepsEnded.Any(ended => ended.EodStepId == begun.EodStepId) })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => new BegunStep(StepName.Of(row.Step), row.HasEnded))];
    }

    /// <summary>Records that the step began for the business date, unless the record says so already.</summary>
    public Task<RecordStepOutcome> Begin(BusinessDate date, StepName step, CancellationToken cancellationToken) =>
        Write(
            date,
            async (context, token) =>
            {
                if (await context.StepsBegun.AsNoTracking().AnyAsync(row => row.BusinessDate == date && row.Step == step.Value, token))
                {
                    return false;
                }

                context.StepsBegun.Add(new EodStepBegunRecord { BusinessDate = date, Step = step.Value, BegunAt = time.GetUtcNow() });
                return true;
            },
            cancellationToken);

    /// <summary>Records that the step, which began for the business date, ended with its count, unless the record says so already.</summary>
    public Task<RecordStepOutcome> End(BusinessDate date, StepName step, StepCount count, CancellationToken cancellationToken) =>
        Write(
            date,
            async (context, token) =>
            {
                var id = await context.StepsBegun.AsNoTracking().Where(row => row.BusinessDate == date && row.Step == step.Value).Select(row => row.EodStepId).SingleAsync(token);
                if (await context.StepsEnded.AsNoTracking().AnyAsync(row => row.EodStepId == id, token))
                {
                    return false;
                }

                context.StepsEnded.Add(new EodStepEndedRecord { EodStepId = id, Counted = count.Value, EndedAt = time.GetUtcNow() });
                return true;
            },
            cancellationToken);

    /// <summary>
    /// One write of the record. It takes the closing date first, so no row is written for a date that is not closing, and the finish waits for the
    /// write. Of two at once the key refuses the second, which is run again and finds the row of the first.
    /// </summary>
    /// <param name="date">The business date.</param>
    /// <param name="add">Adds the row, unless it is there. It says whether it did.</param>
    /// <param name="cancellationToken">Ends the write.</param>
    private async Task<RecordStepOutcome> Write(BusinessDate date, Func<EodDbContext, CancellationToken, Task<bool>> add, CancellationToken cancellationToken)
    {
        var run = await transactions.RecordOnce<RecordStepOutcome>(
            async (transaction, token) =>
            {
                if (await ClosingDateTaking.Take(transaction, date, token) is TakeClosingDateOutcome.NotClosing { Reason: var reason })
                {
                    return new RecordStepOutcome.NotClosing(reason);
                }

                await using var context = transaction.EodContext();
                if (!await add(context, token))
                {
                    return new RecordStepOutcome.AlreadyRecorded();
                }

                await context.SaveChangesAsync(token);
                return new RecordStepOutcome.Recorded();
            },
            cancellationToken);
        return run is UseCaseOutcome<RecordStepOutcome>.Done { Value: var outcome } ? outcome : new RecordStepOutcome.TryAgainLater();
    }
}
