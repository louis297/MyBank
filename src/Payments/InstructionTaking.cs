using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>What taking an instruction gave (CH4 R13).</summary>
public abstract record TakingOutcome
{
    private TakingOutcome()
    {
    }

    /// <summary>The instruction has this answer, for good.</summary>
    public sealed record Answered(string PaymentId, PaymentAnswer Answer) : TakingOutcome;

    /// <summary>The corporate customer has used the instruction id with other content. Nothing changed.</summary>
    public sealed record UsedWithOtherContent : TakingOutcome;

    /// <summary>There is no answer yet. The same instruction may be sent again.</summary>
    public sealed record TryAgainLater : TakingOutcome;
}

/// <summary>
/// The use case that takes a payment instruction (CH4 R17 to R22). It records the instruction before anything else, and
/// goes on from the record: of one corporate customer and one instruction id there is one, however often it is sent. A
/// stop at any place leaves nothing half done: the next request, or completion, goes on from what the store holds.
/// </summary>
public sealed class InstructionTaking(
    ModuleContexts<PaymentsDbContext> contexts, Answering answering, IBookingGate gate, TimeProvider time, ILogger<InstructionTaking> logger)
{
    /// <summary>SQL Server's error for a row that a unique constraint refuses.</summary>
    private const int UniqueKeyBroken = 2627;

    public async Task<TakingOutcome> Take(PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        if (!answering.HasBackend)
        {
            // Nobody could bring it to an answer, so nothing is recorded (R21, R48).
            return new TakingOutcome.TryAgainLater();
        }

        if (!await gate.IsOpen(cancellationToken))
        {
            // Its booking could not be asked for now, so nothing is read and nothing is recorded (CO2 R17).
            return new TakingOutcome.TryAgainLater();
        }

        if (await Recorded(instruction, cancellationToken) is not { } record)
        {
            logger.LogWarning(
                "The instruction {InstructionId} of {CorporateCustomerId} could not be recorded now: the store did not grant its locks three times.",
                instruction.InstructionId, instruction.CorporateCustomerId);
            return new TakingOutcome.TryAgainLater();
        }

        return await contexts.GoOn(answering, record, instruction, logger, cancellationToken);
    }

    /// <summary>
    /// The record under the instruction's id (R17): the one that is there, or a new one, with its booking and its state.
    /// Of two requests at once, the unique key lets one write; the other reads what that one wrote. Null when the store
    /// did not grant its locks.
    /// </summary>
    private async Task<PaymentInstructionRecord?> Recorded(PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        UseCaseOutcome<(PaymentInstructionRecord Record, bool IsNew)> outcome;
        try
        {
            outcome = await contexts.Run(
                async (context, token) => await context.Find(instruction, token) is { } found
                    ? (found, false)
                    : (await Write(context, instruction, token), true),
                cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: UniqueKeyBroken })
        {
            await using var context = contexts.Create();
            return await context.Find(instruction, cancellationToken) ?? throw new InvalidOperationException(
                "A unique key refused the record of an instruction, and the store has no record under its instruction id.", error);
        }

        if (outcome is not UseCaseOutcome<(PaymentInstructionRecord Record, bool IsNew)>.Done { Value: var (record, isNew) })
        {
            return null;
        }

        if (isNew)
        {
            logger.LogInformation(
                "Recorded the payment {PaymentId}: the instruction {InstructionId} of {CorporateCustomerId}, on {Account}, of {Amount}.",
                record.PaymentId, record.InstructionId, record.CorporateCustomerId, record.AccountNumber, instruction.Amount.ToLogText());
        }

        return record;
    }

    /// <summary>Writes the three rows of a first instruction: what was received, its debit, and that it is received.</summary>
    private async Task<PaymentInstructionRecord> Write(PaymentsDbContext context, PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var record = new PaymentInstructionRecord
        {
            PaymentId = PaymentIds.NewPaymentId(),
            CorporateCustomerId = instruction.CorporateCustomerId,
            InstructionId = instruction.InstructionId,
            AccountNumber = instruction.Account.Text,
            Currency = instruction.Amount.Currency,
            Amount = instruction.Amount,
            PayeeName = instruction.Payee.Name,
            PayeeAccount = instruction.Payee.Account,
            Reference = instruction.Reference,
            ReceivedAt = now,
        };
        context.Instructions.Add(record);
        context.Bookings.Add(new BookingRecord
        {
            BookingReference = PaymentIds.NewBookingReference().Text,
            PaymentId = record.PaymentId,
            Direction = StoreWords.Of(Direction.Debit),
            RecordedAt = now,
        });
        context.States.Add(new PaymentStateRecord { PaymentId = record.PaymentId, State = StoreWords.Received, Since = now });
        await context.SaveChangesAsync(cancellationToken);
        return record;
    }
}
