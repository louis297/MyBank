using System.Data;
using System.Diagnostics.Metrics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>
/// One tick of clearing (CH5 R14 to R18). Under the clearing lock it cuts off each window that an operator asked for, asks
/// the backend for the credits that are in a batch, and settles each window that has none left to ask for: each is booked,
/// or has ended because the backend refused it (CH10 R13). It asks for a hundred credits at most, on from the one that it asked
/// for last, and round again (CH11 R9). A stop at any place leaves nothing half done: the next tick goes on from what the store holds.
/// </summary>
/// <remarks>
/// Every write names the state that it changes from, so a row that has gone further is left as it is, and none goes
/// back (R13).
/// </remarks>
public sealed class ClearingTick
{
    public const string BookedCounter = "mybank.payments.clearing.bookings.booked";
    public const string RefusedCounter = "mybank.payments.clearing.bookings.refused";
    public const string SettledCounter = "mybank.payments.clearing.windows.settled";

    /// <summary>The name of the clearing lock.</summary>
    public const string LockName = "MyBank.Payments.Clearing";

    /// <summary>How many credits one tick asks for at most.</summary>
    public const int MostInATick = 100;

    // The steps from one state to the next that clearing makes. Each is one that R13 allows.
    private static readonly (string From, string To) WindowCutOff = StoreWords.Step(WindowState.Requested, WindowState.Settling);
    private static readonly (string From, string To) WindowSettled = StoreWords.Step(WindowState.Settling, WindowState.Settled);
    private static readonly (string From, string To) CreditTaken = StoreWords.Step(ClearingBookingState.Waiting, ClearingBookingState.Settling);
    private static readonly (string From, string To) CreditBooked = StoreWords.Step(ClearingBookingState.Settling, ClearingBookingState.Booked);
    private static readonly (string From, string To) CreditRefused = StoreWords.Step(ClearingBookingState.Settling, ClearingBookingState.Refused);
    private static readonly (string From, string To) PaymentSent = StoreWords.Step(InstructionState.Accepted, InstructionState.Sent);
    private static readonly (string From, string To) PaymentReturned = StoreWords.Step(InstructionState.Sent, InstructionState.Returned);

    private readonly ModuleContexts<PaymentsDbContext> _contexts;
    private readonly IBackendBooking? _backend;
    private readonly GateWatch _gate;
    private readonly TimeProvider _time;
    private readonly Counter<long> _booked;
    private readonly Counter<long> _refused;
    private readonly Counter<long> _settled;
    private readonly ILogger<ClearingTick> _logger;

    /// <summary>The place of the round: the credit that was asked for last. It is in the memory of the worker alone, and no record.</summary>
    private Place? _place;

    /// <param name="contexts">The contexts of the payments module's store.</param>
    /// <param name="backend">The booking side of the backend, or null when the host has none (R34).</param>
    /// <param name="gate">Whether a tick may ask the backend for a booking now (CO2 R17), shared with completion.</param>
    /// <param name="time">The clock of the times that are written.</param>
    /// <param name="meters">Makes the meter of the counters of R23.</param>
    /// <param name="logger">The log.</param>
    public ClearingTick(
        ModuleContexts<PaymentsDbContext> contexts, IBackendBooking? backend, GateWatch gate, TimeProvider time, IMeterFactory meters, ILogger<ClearingTick> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        _contexts = contexts;
        _backend = backend;
        _gate = gate;
        _time = time;
        var meter = meters.Create(Answering.MeterName);
        _booked = meter.CreateCounter<long>(BookedCounter, description: "Credits of simulated clearing that the backend has booked.");
        _refused = meter.CreateCounter<long>(RefusedCounter, description: "Credits of simulated clearing that the backend refused.");
        _settled = meter.CreateCounter<long>(SettledCounter, description: "Settlement windows that were settled.");
        _logger = logger;
    }

    /// <summary>Whether there is a backend to ask (R34).</summary>
    public bool HasBackend => _backend is not null;

    /// <summary>Does the work of one tick, or nothing when another has the clearing lock.</summary>
    public Task Run(CancellationToken cancellationToken) => Run(cancellationToken, cancellationToken);

    /// <summary>Does the work of one tick, or nothing when another has the clearing lock, or when the booking gate is closed (CO2 R17).</summary>
    /// <param name="cancellationToken">Ends the tick after the step that is under way.</param>
    /// <param name="stepToken">Cuts off the step that is under way.</param>
    public async Task Run(CancellationToken cancellationToken, CancellationToken stepToken)
    {
        if (_backend is null || !await _gate.MayBook(cancellationToken))
        {
            return;
        }

        await using var connection = await _contexts.OpenConnection(cancellationToken);
        await using var held = await SessionLock.TryTake(connection, LockName, cancellationToken);
        if (held is null)
        {
            return;
        }

        var contexts = _contexts.On(connection);
        foreach (var number in await WindowsThatAre(contexts, StoreWords.Requested, cancellationToken))
        {
            await Guarded(() => CutOff(contexts, number, stepToken), "cutting off the settlement window", number, cancellationToken, stepToken);
        }

        foreach (var credit in await Credits(contexts, _place, cancellationToken))
        {
            if (!await HasTheLock(connection, cancellationToken))
            {
                _logger.LogWarning("Clearing lost its connection, and the lock with it. The next tick goes on from what the store holds.");
                return;
            }

            _place = new Place(credit.WindowNumber, credit.Booking.Reference.Text);
            await Guarded(() => Book(contexts, _backend, credit, stepToken), "booking the", credit.What, cancellationToken, stepToken);
        }

        foreach (var number in await WindowsThatAre(contexts, StoreWords.Settling, cancellationToken))
        {
            await Guarded(() => Settle(contexts, number, stepToken), "settling the settlement window", number, cancellationToken, stepToken);
        }
    }

    /// <summary>
    /// A credit that is in a batch and not booked yet: of an inward payment, or of an outward payment that comes back, by the
    /// id of either; and what the backend is asked for.
    /// </summary>
    private sealed record WaitingCredit(int WindowNumber, string ParentId, bool IsReturn, BookingRequest Booking)
    {
        /// <summary>What it is, for the counters.</summary>
        public KeyValuePair<string, object?> Kind => new("kind", IsReturn ? "return" : "inwardPayment");

        /// <summary>What it is, for the log.</summary>
        public string What => IsReturn ? $"credit that sends the payment {ParentId} back" : $"credit of the inward payment {ParentId}";
    }

    /// <summary>A place in the order of the credits: by window, and then by booking reference.</summary>
    private sealed record Place(int WindowNumber, string BookingReference);

    /// <summary>One step. A failure of it is logged, and ends neither the tick nor the host.</summary>
    private async Task Guarded(Func<Task> step, string doing, object of, CancellationToken cancellationToken, CancellationToken stepToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await step();
        }
        catch (Exception error) when (!stepToken.IsCancellationRequested)
        {
            _logger.LogError(error, "Clearing failed when {Doing} {Of}. The next tick takes it up again.", doing, of);
        }
    }

    /// <summary>
    /// Whether the connection still has the clearing lock. One that was lost may be opened again by itself, and has no lock
    /// then, so another worker may be at work.
    /// </summary>
    private static async Task<bool> HasTheLock(SqlConnection connection, CancellationToken cancellationToken)
    {
        if (connection.State != ConnectionState.Open)
        {
            return false;
        }

        try
        {
            await using var command = new SqlCommand("SELECT APPLOCK_MODE(N'public', @name, N'Session');", connection);
            command.Parameters.AddWithValue("@name", LockName);
            return await command.ExecuteScalarAsync(cancellationToken) is "Exclusive";
        }
        catch (SqlException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static async Task<List<int>> WindowsThatAre(ModuleContexts<PaymentsDbContext> contexts, string state, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await context.Windows.AsNoTracking().Where(row => row.State == state).OrderBy(row => row.WindowNumber).Select(row => row.WindowNumber).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The cut-off (R15): in one transaction the window takes everything that waits and every accepted instruction. A
    /// window that is no longer requested takes nothing.
    /// </summary>
    private async Task CutOff(ModuleContexts<PaymentsDbContext> contexts, int number, CancellationToken cancellationToken)
    {
        var outcome = await contexts.Run<(int Payments, int Credits)?>(
            async (context, token) =>
            {
                var now = _time.GetUtcNow();
                var changed = await context.Windows
                    .Where(row => row.WindowNumber == number && row.State == WindowCutOff.From)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, WindowCutOff.To).SetProperty(row => row.CutOffAt, now), token);
                if (changed == 0)
                {
                    return null;
                }

                var credits = await context.ClearingBookings
                    .Where(row => row.State == CreditTaken.From)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.State, CreditTaken.To).SetProperty(row => row.WindowNumber, number).SetProperty(row => row.Since, now), token);
                var payments = await context.States
                    .Where(row => row.State == PaymentSent.From)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.State, PaymentSent.To).SetProperty(row => row.WindowNumber, number).SetProperty(row => row.Since, now), token);
                return (payments, credits);
            },
            cancellationToken);
        switch (outcome)
        {
            case UseCaseOutcome<(int Payments, int Credits)?>.Done { Value: var (payments, credits) }:
                _logger.LogInformation("Cut off the settlement window {WindowNumber}. Payments sent: {Payments}. Credits to book: {Credits}.", number, payments, credits);
                break;
            case UseCaseOutcome<(int Payments, int Credits)?>.TryAgainLater:
                _logger.LogWarning("The settlement window {WindowNumber} is not cut off yet: the store did not grant its locks three times.", number);
                break;
        }
    }

    /// <summary>
    /// The credits that a tick asks for (R16): by window, and then by their booking references, on from the place and round again
    /// (CH11 R9). Those up to the place are read only when a tick has room for them.
    /// </summary>
    private static async Task<IReadOnlyList<WaitingCredit>> Credits(ModuleContexts<PaymentsDbContext> contexts, Place? place, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var settling = context.ClearingBookings.AsNoTracking().Where(row => row.State == StoreWords.Settling);
        if (place is not { WindowNumber: var window, BookingReference: var reference })
        {
            return Round.Of(await First(context, settling, cancellationToken), [], MostInATick);
        }

        var after = await First(
            context,
            settling.Where(row => row.WindowNumber > window || (row.WindowNumber == window && string.Compare(row.BookingReference, reference) > 0)),
            cancellationToken);
        var upToThePlace = after.Count == MostInATick
            ? []
            : await First(
                context,
                settling.Where(row => row.WindowNumber < window || (row.WindowNumber == window && string.Compare(row.BookingReference, reference) <= 0)),
                cancellationToken);
        return Round.Of(after, upToThePlace, MostInATick);
    }

    /// <summary>The first of some clearing bookings, as many as a tick asks for, each with what the backend is asked for.</summary>
    private static async Task<List<WaitingCredit>> First(PaymentsDbContext context, IQueryable<ClearingBookingRecord> some, CancellationToken cancellationToken)
    {
        var rows = await some
            .OrderBy(row => row.WindowNumber).ThenBy(row => row.BookingReference)
            .Take(MostInATick)
            .Join(context.Bookings, row => row.BookingReference, booking => booking.BookingReference, (row, booking) => new
            {
                row,
                Inward = context.InwardPayments.SingleOrDefault(inward => inward.InwardPaymentId == booking.InwardPaymentId),
                Instruction = context.Instructions.SingleOrDefault(instruction => instruction.PaymentId == booking.PaymentId),
            })
            .OrderBy(of => of.row.WindowNumber).ThenBy(of => of.row.BookingReference)
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(of =>
            {
                var (parentId, account, amount) = of.Inward is { } inward
                    ? (inward.InwardPaymentId, inward.AccountNumber, inward.Amount)
                    : (of.Instruction!.PaymentId, of.Instruction.AccountNumber, of.Instruction.Amount!);
                return new WaitingCredit(
                    of.row.WindowNumber!.Value,
                    parentId,
                    IsReturn: of.Inward is null,
                    BookingRequest.Of(AccountNumber.Of(account), Direction.Credit, amount, BookingReference.Of(of.row.BookingReference)));
            }),
        ];
    }

    /// <summary>Asks the backend for one credit, with no transaction open, and writes that it is booked, or refused (R16, CH10 R13).</summary>
    private async Task Book(ModuleContexts<PaymentsDbContext> contexts, IBackendBooking backend, WaitingCredit credit, CancellationToken cancellationToken)
    {
        switch (await backend.Book(credit.Booking, cancellationToken))
        {
            case BookingAnswer.Booked:
                await WriteBooked(contexts, credit, cancellationToken);
                break;

            case BookingAnswer.TryAgainLater later:
                _logger.LogWarning(
                    "The {Credit}, in the settlement window {WindowNumber}, is not booked yet: {Reason}.",
                    credit.What, credit.WindowNumber, later.Reason);
                await contexts.KeepLastSaid(credit.Booking.Reference, later.Reason, _time, _logger, cancellationToken);
                break;

            case BookingAnswer.Refused { Reason: not RefusalReason.InsufficientFunds } refused:
                await WriteRefused(contexts, credit, StoreWords.Of(refused.Reason), cancellationToken);
                break;

            case BookingAnswer.Refused refused:
                // No credit is refused for lack of money, so this is a fault (CH10 R13). It is not given up.
                _logger.LogError(
                    "The backend refused the {Credit}, in the settlement window {WindowNumber}, with {Reason}. It is asked for again.",
                    credit.What, credit.WindowNumber, refused.Reason);
                break;

            case var other:
                throw new InvalidOperationException($"The port gave an answer of the kind {other.GetType().Name}.");
        }
    }

    /// <summary>Writes that a credit is booked and, when it sends a payment back, that the payment is returned: both or neither.</summary>
    private async Task WriteBooked(ModuleContexts<PaymentsDbContext> contexts, WaitingCredit credit, CancellationToken cancellationToken)
    {
        var reference = credit.Booking.Reference.Text;
        var outcome = await contexts.Run(
            async (context, token) =>
            {
                var now = _time.GetUtcNow();
                var changed = await context.ClearingBookings
                    .Where(row => row.BookingReference == reference && row.State == CreditBooked.From)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, CreditBooked.To).SetProperty(row => row.Since, now), token);
                if (changed == 1 && credit.IsReturn)
                {
                    var returned = await context.States
                        .Where(row => row.PaymentId == credit.ParentId && row.State == PaymentReturned.From)
                        .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, PaymentReturned.To).SetProperty(row => row.Since, now), token);
                    if (returned != 1)
                    {
                        throw new InvalidOperationException($"The payment {credit.ParentId} comes back, and is not sent.");
                    }
                }

                return changed;
            },
            cancellationToken);
        switch (outcome)
        {
            case UseCaseOutcome<int>.Done { Value: 1 }:
                _booked.Add(1, credit.Kind);
                _logger.LogInformation("Booked the {Credit}, in the settlement window {WindowNumber}.", credit.What, credit.WindowNumber);
                break;
            case UseCaseOutcome<int>.TryAgainLater:
                _logger.LogWarning("The {Credit} is booked, and not marked so yet: the store did not grant its locks three times.", credit.What);
                break;
        }
    }

    /// <summary>
    /// Writes that the backend refused a credit, and why, which ends it (CH10 R13). Nothing else changes: a payment that came
    /// back stays sent, and the bank holds the money. The bank tells of it by an entry at level Error (CH10 R15).
    /// </summary>
    private async Task WriteRefused(ModuleContexts<PaymentsDbContext> contexts, WaitingCredit credit, string reason, CancellationToken cancellationToken)
    {
        var reference = credit.Booking.Reference.Text;
        var outcome = await contexts.Run(
            async (context, token) =>
            {
                var now = _time.GetUtcNow();
                return await context.ClearingBookings
                    .Where(row => row.BookingReference == reference && row.State == CreditRefused.From)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.State, CreditRefused.To).SetProperty(row => row.RefusalReason, reason).SetProperty(row => row.Since, now), token);
            },
            cancellationToken);
        switch (outcome)
        {
            case UseCaseOutcome<int>.Done { Value: 1 }:
                _refused.Add(1, credit.Kind, new KeyValuePair<string, object?>("reason", reason));
                _logger.LogError(
                    "The backend refused the {Credit}, on the account {AccountNumber}, in the settlement window {WindowNumber}, with {Reason}. It is not asked for again.",
                    credit.What, credit.Booking.Account.Text, credit.WindowNumber, reason);
                break;
            case UseCaseOutcome<int>.TryAgainLater:
                _logger.LogWarning("The {Credit} is refused, and not marked so yet: the store did not grant its locks three times.", credit.What);
                break;
        }
    }

    /// <summary>Settles a window when no credit of its batch is still to be booked (R17). It waits for no other window.</summary>
    private async Task Settle(ModuleContexts<PaymentsDbContext> contexts, int number, CancellationToken cancellationToken)
    {
        var outcome = await contexts.Run(
            async (context, token) =>
            {
                var now = _time.GetUtcNow();
                return await context.Windows
                    .Where(row => row.WindowNumber == number && row.State == WindowSettled.From
                        && !context.ClearingBookings.Any(booking => booking.WindowNumber == number && booking.State == StoreWords.Settling))
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, WindowSettled.To).SetProperty(row => row.SettledAt, now), token);
            },
            cancellationToken);
        switch (outcome)
        {
            case UseCaseOutcome<int>.Done { Value: 1 }:
                _settled.Add(1);
                _logger.LogInformation("The settlement window {WindowNumber} is settled.", number);
                break;
            case UseCaseOutcome<int>.TryAgainLater:
                _logger.LogWarning("The settlement window {WindowNumber} is not settled yet: the store did not grant its locks three times.", number);
                break;
        }
    }
}
