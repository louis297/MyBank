using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>Who brings an instruction to its answer.</summary>
public enum Answerer
{
    /// <summary>A request that sent the instruction.</summary>
    Request,

    /// <summary>Completion (CH4 R24).</summary>
    Completion,
}

/// <summary>
/// Brings an instruction of either kind to its answer (CH4 R20 and R21, CH6 R16), for a request and for completion alike. One is at work on an
/// instruction at a time, under a lock that the session owns; the backend is asked with no transaction open; and the
/// answer is in the store before anybody is given it.
/// </summary>
public sealed class Answering
{
    public const string MeterName = "MyBank.Payments";
    public const string AnsweredCounter = "mybank.payments.instructions.answered";

    private readonly ModuleContexts<PaymentsDbContext> _contexts;
    private readonly IBackendBooking? _backend;
    private readonly TimeProvider _time;
    private readonly Counter<long> _answered;
    private readonly ILogger<Answering> _logger;

    /// <param name="contexts">The contexts of the payments module's store.</param>
    /// <param name="backend">The booking side of the backend, or null when the host has none (R48).</param>
    /// <param name="time">The clock of the times that are written.</param>
    /// <param name="meters">Makes the meter of the counter of R25.</param>
    /// <param name="logger">The log.</param>
    public Answering(
        ModuleContexts<PaymentsDbContext> contexts, IBackendBooking? backend, TimeProvider time, IMeterFactory meters, ILogger<Answering> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        _contexts = contexts;
        _backend = backend;
        _time = time;
        _answered = meters.Create(MeterName).CreateCounter<long>(AnsweredCounter, description: "Payment instructions that were given their answer.");
        _logger = logger;
    }

    /// <summary>Whether there is a backend to ask (R48).</summary>
    public bool HasBackend => _backend is not null;

    /// <summary>The name of the instruction lock (R20).</summary>
    public static string LockName(string paymentId) => "MyBank.Payments." + paymentId;

    /// <summary>
    /// The answer of the instruction: the one the store holds, or the one the backend now leads to. Null for "try again
    /// later": another is at work on the instruction, or the backend gave no answer.
    /// </summary>
    public async Task<PaymentAnswer?> Answer(string paymentId, Answerer answerer, CancellationToken cancellationToken)
    {
        if (_backend is null)
        {
            return null;
        }

        await using var connection = await _contexts.OpenConnection(cancellationToken);
        await using var held = await SessionLock.TryTake(connection, LockName(paymentId), cancellationToken);
        return held is null ? null : await AnswerLocked(_contexts.On(connection), _backend, paymentId, answerer, cancellationToken);
    }

    private async Task<PaymentAnswer?> AnswerLocked(
        ModuleContexts<PaymentsDbContext> contexts, IBackendBooking backend, string paymentId, Answerer answerer, CancellationToken cancellationToken)
    {
        BookingRequest booking;
        bool sendsBack;
        await using (var context = contexts.Create())
        {
            if (await context.Answers.AsNoTracking().SingleOrDefaultAsync(row => row.PaymentId == paymentId, cancellationToken) is { } there)
            {
                return StoreWords.AnswerOf(there);
            }

            var instruction = await context.Instructions.AsNoTracking().SingleAsync(row => row.PaymentId == paymentId, cancellationToken);
            var debit = StoreWords.Of(Direction.Debit);
            var row = await context.Bookings.AsNoTracking().SingleAsync(row => row.PaymentId == paymentId && row.Direction == debit, cancellationToken);
            sendsBack = instruction.ReturnOf is not null;

            // A return instruction has no amount of its own: an inward payment goes back in whole (CH6 R16).
            var amount = sendsBack ? (await context.InwardPaymentOfReturnDebit(row.BookingReference, cancellationToken)).Amount : instruction.Amount!;
            booking = BookingRequest.Of(AccountNumber.Of(instruction.AccountNumber), Direction.Debit, amount, BookingReference.Of(row.BookingReference));
        }

        var returnDebit = sendsBack ? booking.Reference.Text : null;
        switch (await backend.Book(booking, cancellationToken))
        {
            case BookingAnswer.Booked:
                return await Write(contexts, paymentId, refusal: null, returnDebit, answerer, cancellationToken);

            case BookingAnswer.Refused refused:
                var rejected = await Write(contexts, paymentId, refused.Reason, returnDebit, answerer, cancellationToken);
                if (rejected is not null && refused.Reason is RefusalReason.UnknownAccount or RefusalReason.CurrencyDiffers)
                {
                    // The bank's own records and the backend do not agree about the account. An operator has to put that right (CH10 R10).
                    _logger.LogError(
                        "The backend refused the debit of the payment {PaymentId} on the account {AccountNumber} with {Reason}: it does not know the account as the bank does.",
                        paymentId, booking.Account.Text, StoreWords.Of(refused.Reason));
                }

                return rejected;

            case BookingAnswer.TryAgainLater later:
                _logger.LogWarning("The payment {PaymentId} has no answer yet: {Reason}.", paymentId, later.Reason);
                await contexts.KeepLastSaid(booking.Reference, later.Reason, _time, _logger, cancellationToken);
                return null;

            case var other:
                throw new InvalidOperationException($"The port gave an answer of the kind {other.GetType().Name}.");
        }
    }

    /// <summary>
    /// Writes the answer and the state in one transaction, and gives the answer once that has committed: rejected with the code
    /// of the refusal, or accepted when there is none. The key of the answer lets the database refuse a second one (R28). With
    /// the answer of a return instruction goes the end of its return debit (CH6 R16, CH10 R11). When another has ended that one,
    /// nothing is written, and there is no answer to give (CH11 R15).
    /// </summary>
    private async Task<PaymentAnswer?> Write(
        ModuleContexts<PaymentsDbContext> contexts, string paymentId, RefusalReason? refusal, string? returnDebit, Answerer answerer, CancellationToken cancellationToken)
    {
        PaymentAnswer answer = refusal is { } reason ? new PaymentAnswer.Rejected(RejectionReason.CodeOf(reason)) : new PaymentAnswer.Accepted();
        var outcome = await contexts.Run(
            async (context, token) =>
            {
                var now = _time.GetUtcNow();
                if (returnDebit is not null && !await context.EndReturnDebit(returnDebit, refusal, now, token))
                {
                    return false;
                }

                var written = StoreWords.RowOf(paymentId, answer, answerer, now);
                context.Answers.Add(written);
                var state = await context.States.SingleAsync(row => row.PaymentId == paymentId, token);
                (state.State, state.Since) = (written.Answer, now);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
        if (outcome is not UseCaseOutcome<bool>.Done { Value: var isWritten })
        {
            _logger.LogWarning("The payment {PaymentId} has no answer yet: the store did not grant its locks three times.", paymentId);
            return null;
        }

        if (!isWritten)
        {
            _logger.LogEndedByAnother(returnDebit!);
            return null;
        }

        WasWritten(paymentId, answer, answerer);
        return answer;
    }

    /// <summary>Counts and logs an answer whose transaction has committed (R25).</summary>
    internal void WasWritten(string paymentId, PaymentAnswer answer, Answerer answerer)
    {
        var (word, reason) = StoreWords.Of(answer);
        var writer = StoreWords.Of(answerer);
        _answered.Add(1, new("answer", word), new("writer", writer));
        _logger.LogInformation(
            "The payment {PaymentId} is {Answer}{Reason}, written by {Writer}.", paymentId, word, reason is null ? string.Empty : $" with {reason}", writer);
    }
}
