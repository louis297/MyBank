using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>What recalling an inward payment gave (CH6 R23 to R25).</summary>
public abstract record RecallOutcome
{
    private RecallOutcome()
    {
    }

    /// <summary>The debit is booked: the inward payment has gone back. For good.</summary>
    public sealed record Recalled : RecallOutcome;

    /// <summary>The account did not hold the money, and nothing was booked. For good.</summary>
    public sealed record NotCovered : RecallOutcome;

    /// <summary>
    /// The backend refused the debit for another reason than lack of money, and nothing was booked (CH10 R12). For good. The
    /// reason is in the port's words.
    /// </summary>
    public sealed record Refused(string Reason) : RecallOutcome;

    /// <summary>No inward payment has the id.</summary>
    public sealed record UnknownInwardPayment : RecallOutcome;

    /// <summary>The inward payment was recalled under another request id. The state is that of that recall's return debit.</summary>
    public sealed record AlreadyRecalled(string State) : RecallOutcome;

    /// <summary>The credit of the inward payment is not booked: it is waiting, settling or refused.</summary>
    public sealed record NotArrived(string State) : RecallOutcome;

    /// <summary>The customer has sent the inward payment back.</summary>
    public sealed record AlreadyReturned : RecallOutcome;

    /// <summary>The request id was used for another inward payment. Nothing changed.</summary>
    public sealed record RequestIdReused : RecallOutcome;

    /// <summary>There is no outcome yet. The same request may be sent again.</summary>
    public sealed record TryAgainLater : RecallOutcome;
}

/// <summary>
/// The use case by which an operator recalls an inward payment (CH6 R21 to R26). It records the recall and its debit, and then
/// asks the backend for the debit, whose answer is the outcome of the recall: recalled, not covered, or refused (CH10 R12). The
/// outcome is in the store before anybody is given it, and stands. A repeat, or completion, goes on from what the store holds.
/// </summary>
public sealed class Recalling
{
    public const string AnsweredCounter = "mybank.payments.recalls.answered";

    private static readonly string Credit = StoreWords.Of(Direction.Credit);
    private static readonly string Debit = StoreWords.Of(Direction.Debit);

    private readonly ModuleContexts<PaymentsDbContext> _contexts;
    private readonly IBackendBooking? _backend;
    private readonly IBookingGate _gate;
    private readonly TimeProvider _time;
    private readonly Counter<long> _answered;
    private readonly ILogger<Recalling> _logger;

    /// <param name="contexts">The contexts of the payments module's store.</param>
    /// <param name="backend">The booking side of the backend, or null when the host has none (R36).</param>
    /// <param name="gate">Whether the bank may ask its backend for a booking now (CO2 R17).</param>
    /// <param name="time">The clock of the times that are written.</param>
    /// <param name="meters">Makes the meter of the counter of R28.</param>
    /// <param name="logger">The log.</param>
    public Recalling(
        ModuleContexts<PaymentsDbContext> contexts, IBackendBooking? backend, IBookingGate gate, TimeProvider time, IMeterFactory meters, ILogger<Recalling> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        _contexts = contexts;
        _backend = backend;
        _gate = gate;
        _time = time;
        _answered = meters.Create(Answering.MeterName).CreateCounter<long>(AnsweredCounter, description: "Recalls of inward payments that got their outcome.");
        _logger = logger;
    }

    /// <summary>The name of the recall lock (R24).</summary>
    public static string LockName(string inwardPaymentId) => "MyBank.Payments.Recall." + inwardPaymentId;

    /// <summary>Records the recall of an inward payment, or finds it, and brings it to its outcome.</summary>
    public async Task<RecallOutcome> Recall(RequestId requestId, string inwardPaymentId, string operatorName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestId);
        if (_backend is null)
        {
            // Nobody could bring it to an outcome, so nothing is read and nothing is recorded (R23, R36).
            return new RecallOutcome.TryAgainLater();
        }

        if (!await _gate.IsOpen(cancellationToken))
        {
            // Its debit could not be asked for now, and so here too (CO2 R17).
            return new RecallOutcome.TryAgainLater();
        }

        var outcome = await _contexts.RecordReturnDebitOnce(
            async (context, token) => await context.Recalls.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == requestId.Text, token) is { } there
                ? new Recording(string.Equals(there.InwardPaymentId, inwardPaymentId, StringComparison.Ordinal) ? null : new RecallOutcome.RequestIdReused(), IsNew: false)
                : await First(context, requestId, inwardPaymentId, operatorName, token),
            cancellationToken);
        if (outcome is not UseCaseOutcome<Recording>.Done { Value: var recording })
        {
            _logger.LogWarning("The recall of the request {RequestId} could not be recorded now: the store did not grant its locks, or others were first.", requestId.Text);
            return new RecallOutcome.TryAgainLater();
        }

        if (recording.No is { } no)
        {
            if (no is RecallOutcome.RequestIdReused)
            {
                _logger.LogWarning("{Operator} sent the request id {RequestId} again for another inward payment. The recall that has it is as it was.", operatorName, requestId.Text);
            }

            return no;
        }

        if (recording.IsNew)
        {
            _logger.LogInformation("Recorded the recall of the inward payment {InwardPaymentId}, asked for by {Operator}.", inwardPaymentId, operatorName);
        }

        return await Finish(inwardPaymentId, Answerer.Request, cancellationToken);
    }

    /// <summary>
    /// Brings a recall that is recorded to its outcome (R24), for a request and for completion alike: the one that the store
    /// holds, or the one that the backend now leads to. One is at work on a recall at a time, and the backend is asked with no
    /// transaction open.
    /// </summary>
    public async Task<RecallOutcome> Finish(string inwardPaymentId, Answerer answerer, CancellationToken cancellationToken)
    {
        if (_backend is null)
        {
            return new RecallOutcome.TryAgainLater();
        }

        // An outcome that is there is given without the lock, which another request may hold.
        await using (var context = _contexts.Create())
        {
            if (OutcomeOf(await DebitOf(context, inwardPaymentId, cancellationToken)) is { } there)
            {
                return there;
            }
        }

        await using var connection = await _contexts.OpenConnection(cancellationToken);
        await using var held = await SessionLock.TryTake(connection, LockName(inwardPaymentId), cancellationToken);
        return held is null ? new RecallOutcome.TryAgainLater() : await FinishLocked(_contexts.On(connection), _backend, inwardPaymentId, answerer, cancellationToken);
    }

    private async Task<RecallOutcome> FinishLocked(
        ModuleContexts<PaymentsDbContext> contexts, IBackendBooking backend, string inwardPaymentId, Answerer answerer, CancellationToken cancellationToken)
    {
        BookingRequest booking;
        await using (var context = contexts.Create())
        {
            var debit = await DebitOf(context, inwardPaymentId, cancellationToken);
            if (OutcomeOf(debit) is { } there)
            {
                return there;
            }

            var inward = await context.InwardPayments.AsNoTracking().SingleAsync(row => row.InwardPaymentId == inwardPaymentId, cancellationToken);
            booking = BookingRequest.Of(AccountNumber.Of(inward.AccountNumber), Direction.Debit, inward.Amount, BookingReference.Of(debit.BookingReference));
        }

        switch (await backend.Book(booking, cancellationToken))
        {
            case BookingAnswer.Booked:
                return await Write(contexts, inwardPaymentId, booking.Reference, refusal: null, answerer, cancellationToken);

            case BookingAnswer.Refused refused:
                return await Write(contexts, inwardPaymentId, booking.Reference, refused.Reason, answerer, cancellationToken);

            case BookingAnswer.TryAgainLater later:
                _logger.LogWarning("The recall of the inward payment {InwardPaymentId} has no outcome yet: {Reason}.", inwardPaymentId, later.Reason);
                await contexts.KeepLastSaid(booking.Reference, later.Reason, _time, _logger, cancellationToken);
                return new RecallOutcome.TryAgainLater();

            case var other:
                throw new InvalidOperationException($"The port gave an answer of the kind {other.GetType().Name}.");
        }
    }

    /// <summary>
    /// Writes the outcome, which is the state of the return debit with its reason, and gives it once that has committed. When another
    /// has ended the return debit, nothing is written, and it is "try again later" (CH11 R15).
    /// </summary>
    private async Task<RecallOutcome> Write(
        ModuleContexts<PaymentsDbContext> contexts, string inwardPaymentId, BookingReference reference, RefusalReason? refusal, Answerer answerer, CancellationToken cancellationToken)
    {
        var written = await contexts.Run((context, token) => context.EndReturnDebit(reference.Text, refusal, _time.GetUtcNow(), token), cancellationToken);
        if (written is not UseCaseOutcome<bool>.Done { Value: var isWritten })
        {
            _logger.LogWarning("The recall of the inward payment {InwardPaymentId} has no outcome yet: the store did not grant its locks three times.", inwardPaymentId);
            return new RecallOutcome.TryAgainLater();
        }

        if (!isWritten)
        {
            _logger.LogEndedByAnother(reference.Text);
            return new RecallOutcome.TryAgainLater();
        }

        var outcome = refusal is { } reason ? OfRefusal(StoreWords.Of(reason)) : new RecallOutcome.Recalled();
        var (word, said) = outcome switch
        {
            RecallOutcome.Refused refused => ("refused", $"refused with {refused.Reason}"),
            RecallOutcome.NotCovered => ("notCovered", "not covered"),
            _ => ("recalled", "recalled"),
        };
        _answered.Add(1, new KeyValuePair<string, object?>("outcome", word));
        _logger.LogInformation("The recall of the inward payment {InwardPaymentId} is {Outcome}, written by {Writer}.", inwardPaymentId, said, StoreWords.Of(answerer));
        return outcome;
    }

    /// <summary>What the transaction of R23 gave: a no, or that the recall is there.</summary>
    private sealed record Recording(RecallOutcome? No, bool IsNew);

    /// <summary>A request id that no recall has: the first no that holds, or the three rows of a recall.</summary>
    private async Task<Recording> First(PaymentsDbContext context, RequestId requestId, string inwardPaymentId, string operatorName, CancellationToken cancellationToken)
    {
        if (await NoOf(context, inwardPaymentId, cancellationToken) is { } no)
        {
            return new Recording(no, IsNew: false);
        }

        var now = _time.GetUtcNow();
        context.Recalls.Add(new RecallRecord
        {
            InwardPaymentId = inwardPaymentId,
            RequestId = requestId.Text,
            RequestedBy = operatorName,
            RequestedAt = now,
        });
        context.AddReturnDebit(
            new BookingRecord
            {
                BookingReference = PaymentIds.NewBookingReference().Text,
                InwardPaymentId = inwardPaymentId,
                Direction = Debit,
                RecordedAt = now,
            },
            inwardPaymentId);
        await context.SaveChangesAsync(cancellationToken);
        return new Recording(No: null, IsNew: true);
    }

    /// <summary>Why the inward payment cannot be recalled now, the first of the noes of R23 that holds, or null.</summary>
    private static async Task<RecallOutcome?> NoOf(PaymentsDbContext context, string inwardPaymentId, CancellationToken cancellationToken)
    {
        var credit = await context.Bookings.AsNoTracking()
            .Where(booking => booking.InwardPaymentId == inwardPaymentId && booking.Direction == Credit)
            .Join(context.ClearingBookings, booking => booking.BookingReference, clearing => clearing.BookingReference, (_, clearing) => clearing.State)
            .SingleOrDefaultAsync(cancellationToken);
        if (credit is null)
        {
            // Every inward payment has its credit from the transaction that recorded it (CH5 R10).
            return new RecallOutcome.UnknownInwardPayment();
        }

        // The return debit is read before the recall. A recall and its return debit are written together, so when the debit that
        // was read is that of another request's recall, the read after it finds the recall.
        var debit = await context.StateOfReturnDebit(inwardPaymentId, cancellationToken);
        if (await context.Recalls.AnyAsync(row => row.InwardPaymentId == inwardPaymentId, cancellationToken))
        {
            return new RecallOutcome.AlreadyRecalled((await DebitOf(context, inwardPaymentId, cancellationToken)).State);
        }

        if (credit != StoreWords.Booked)
        {
            return new RecallOutcome.NotArrived(credit);
        }

        return debit switch
        {
            StoreWords.Booked => new RecallOutcome.AlreadyReturned(),
            StoreWords.Asking => new RecallOutcome.TryAgainLater(),
            _ => null,
        };
    }

    /// <summary>The return debit of the recall of an inward payment: the one whose booking is for the inward payment itself.</summary>
    private static Task<ReturnDebitRecord> DebitOf(PaymentsDbContext context, string inwardPaymentId, CancellationToken cancellationToken) =>
        context.Bookings.AsNoTracking()
            .Where(booking => booking.InwardPaymentId == inwardPaymentId && booking.Direction == Debit)
            .Join(context.ReturnDebits, booking => booking.BookingReference, debit => debit.BookingReference, (_, debit) => debit)
            .SingleAsync(cancellationToken);

    /// <summary>The outcome that the return debit says, or null while there is none.</summary>
    private static RecallOutcome? OutcomeOf(ReturnDebitRecord debit) => debit.State switch
    {
        StoreWords.Booked => new RecallOutcome.Recalled(),
        StoreWords.Refused => OfRefusal(debit.RefusalReason),
        _ => null,
    };

    /// <summary>The outcome of a debit that was refused. A row with no reason is from before there were any, and was not covered (CH10 R11).</summary>
    private static RecallOutcome OfRefusal(string? reason) =>
        reason is null || reason == StoreWords.Of(RefusalReason.InsufficientFunds) ? new RecallOutcome.NotCovered() : new RecallOutcome.Refused(reason);
}
