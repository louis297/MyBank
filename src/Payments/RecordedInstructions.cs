using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>What the taking of an instruction does with its record, whichever kind the instruction is (CH4 R19, CH6 R13).</summary>
internal static class RecordedInstructions
{
    /// <summary>The record that the corporate customer has under the instruction id, of either kind, or null.</summary>
    public static Task<PaymentInstructionRecord?> Find(this PaymentsDbContext context, Instruction instruction, CancellationToken cancellationToken) =>
        context.Instructions.AsNoTracking().SingleOrDefaultAsync(
            row => row.CorporateCustomerId == instruction.CorporateCustomerId && row.InstructionId == instruction.InstructionId, cancellationToken);

    /// <summary>
    /// Goes on from the record: used with other content, the answer that is there, or the one that the backend now leads to.
    /// </summary>
    public static async Task<TakingOutcome> GoOn(
        this ModuleContexts<PaymentsDbContext> contexts, Answering answering, PaymentInstructionRecord record, Instruction instruction, ILogger logger, CancellationToken cancellationToken)
    {
        if (record.Content() != instruction)
        {
            logger.LogWarning(
                "{CorporateCustomerId} sent the instruction id {InstructionId} again with other content. The payment {PaymentId} is as it was.",
                instruction.CorporateCustomerId, instruction.InstructionId, record.PaymentId);
            return new TakingOutcome.UsedWithOtherContent();
        }

        // An answer that is there is given without the lock, which another request may hold (CH4 R19).
        await using var context = contexts.Create();
        var answer = await context.Answers.AsNoTracking().SingleOrDefaultAsync(row => row.PaymentId == record.PaymentId, cancellationToken) is { } row
            ? StoreWords.AnswerOf(row)
            : await answering.Answer(record.PaymentId, Answerer.Request, cancellationToken);
        return answer is null ? new TakingOutcome.TryAgainLater() : new TakingOutcome.Answered(record.PaymentId, answer);
    }
}
