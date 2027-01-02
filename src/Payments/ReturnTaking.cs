using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>What bank-api's return route hands to (CH6 R11).</summary>
public interface IReturnTaking
{
    /// <summary>Takes a return instruction.</summary>
    /// <param name="instruction">What the client sent.</param>
    /// <param name="returnOfBooking">The booking reference that the entry carries, or null when there is no such entry or it carries none.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    Task<TakingOutcome> Take(ReturnInstruction instruction, BookingReference? returnOfBooking, CancellationToken cancellationToken);
}

/// <summary>
/// The use case that takes a return instruction (CH6 R13 to R17). A return instruction is an instruction: it is recorded before
/// anything else, and goes on from its record. What makes it one of its own is what is recorded: the inward payment that it names
/// goes back once, so one debit at most is asked for or made at a time, and the bank rejects one that names no inward payment of
/// the account, or one that has gone back, with no backend asked.
/// </summary>
public sealed class ReturnTaking(
    ModuleContexts<PaymentsDbContext> contexts, Answering answering, IBookingGate gate, TimeProvider time, ILogger<ReturnTaking> logger) : IReturnTaking
{
    private static readonly string Credit = StoreWords.Of(Direction.Credit);

    public async Task<TakingOutcome> Take(ReturnInstruction instruction, BookingReference? returnOfBooking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        if (!answering.HasBackend)
        {
            // Nobody could bring it to an answer, so nothing is recorded (R16, R36).
            return new TakingOutcome.TryAgainLater();
        }

        if (!await gate.IsOpen(cancellationToken))
        {
            // Its booking could not be asked for now, so nothing is read and nothing is recorded (CO2 R17).
            return new TakingOutcome.TryAgainLater();
        }

        var outcome = await contexts.RecordReturnDebitOnce(
            async (context, token) => await context.Find(instruction, token) is { } found
                ? new Recording(found, IsNew: false)
                : await First(context, instruction, returnOfBooking, token),
            cancellationToken);
        if (outcome is not UseCaseOutcome<Recording>.Done { Value: var recording })
        {
            logger.LogWarning(
                "The return instruction {InstructionId} of {CorporateCustomerId} could not be recorded now: the store did not grant its locks, or others were first.",
                instruction.InstructionId, instruction.CorporateCustomerId);
            return new TakingOutcome.TryAgainLater();
        }

        if (recording.Record is not { } record)
        {
            logger.LogInformation(
                "The return instruction {InstructionId} of {CorporateCustomerId} is not recorded: the inward payment is being asked back already.",
                instruction.InstructionId, instruction.CorporateCustomerId);
            return new TakingOutcome.TryAgainLater();
        }

        if (recording.IsNew)
        {
            logger.LogInformation(
                "Recorded the payment {PaymentId}: the return instruction {InstructionId} of {CorporateCustomerId}, on {Account}, for the entry {ReturnOf}.",
                record.PaymentId, record.InstructionId, record.CorporateCustomerId, record.AccountNumber, record.ReturnOf);
        }

        if (recording.Rejection is { } rejection)
        {
            answering.WasWritten(record.PaymentId, rejection, Answerer.Request);
            return new TakingOutcome.Answered(record.PaymentId, rejection);
        }

        return await contexts.GoOn(answering, record, instruction, logger, cancellationToken);
    }

    /// <summary>What the transaction of R15 gave.</summary>
    /// <param name="Record">The record, or null when the inward payment is asked for already and nothing was written.</param>
    /// <param name="IsNew">Whether this request wrote the record.</param>
    /// <param name="Rejection">The answer that was written with the record, when the bank rejects the instruction itself.</param>
    private sealed record Recording(PaymentInstructionRecord? Record, bool IsNew, PaymentAnswer? Rejection = null);

    /// <summary>An instruction id that the corporate customer has not used: the first of (a) to (d) of R15 that holds.</summary>
    private async Task<Recording> First(PaymentsDbContext context, ReturnInstruction instruction, BookingReference? returnOfBooking, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var record = new PaymentInstructionRecord
        {
            PaymentId = PaymentIds.NewPaymentId(),
            CorporateCustomerId = instruction.CorporateCustomerId,
            InstructionId = instruction.InstructionId,
            AccountNumber = instruction.Account.Text,
            ReturnOf = instruction.ReturnOf,
            ReturnOfBooking = returnOfBooking?.Text,
            ReceivedAt = now,
        };
        var inwardPaymentId = returnOfBooking is null ? null : await InwardPaymentOf(context, returnOfBooking, instruction.Account, cancellationToken);
        if (inwardPaymentId is null)
        {
            return await Reject(NoReturn.NoInwardPayment);
        }

        switch (await context.StateOfReturnDebit(inwardPaymentId, cancellationToken))
        {
            case StoreWords.Booked:
                return await Reject(NoReturn.GoneBack);

            case StoreWords.Asking:
                return new Recording(Record: null, IsNew: false);
        }

        context.Instructions.Add(record);
        context.AddReturnDebit(
            new BookingRecord
            {
                BookingReference = PaymentIds.NewBookingReference().Text,
                PaymentId = record.PaymentId,
                Direction = StoreWords.Of(Direction.Debit),
                RecordedAt = now,
            },
            inwardPaymentId);
        context.States.Add(new PaymentStateRecord { PaymentId = record.PaymentId, State = StoreWords.Received, Since = now });
        await context.SaveChangesAsync(cancellationToken);
        return new Recording(record, IsNew: true);

        async Task<Recording> Reject(NoReturn reason)
        {
            var rejection = new PaymentAnswer.Rejected(RejectionReason.CodeOf(reason));
            context.Instructions.Add(record);
            context.States.Add(new PaymentStateRecord { PaymentId = record.PaymentId, State = StoreWords.Rejected, Since = now });
            context.Answers.Add(StoreWords.RowOf(record.PaymentId, rejection, Answerer.Request, now));
            await context.SaveChangesAsync(cancellationToken);
            return new Recording(record, IsNew: true, rejection);
        }
    }

    /// <summary>The inward payment for the account whose credit has the booking reference, or null.</summary>
    private static Task<string?> InwardPaymentOf(PaymentsDbContext context, BookingReference reference, AccountNumber account, CancellationToken cancellationToken) =>
        context.Bookings.AsNoTracking()
            .Where(booking => booking.BookingReference == reference.Text && booking.Direction == Credit)
            .Join(context.InwardPayments.Where(inward => inward.AccountNumber == account.Text), booking => booking.InwardPaymentId, inward => inward.InwardPaymentId, (_, inward) => inward.InwardPaymentId)
            .SingleOrDefaultAsync(cancellationToken);
}
