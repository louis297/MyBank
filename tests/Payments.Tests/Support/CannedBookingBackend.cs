using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;

namespace MyBank.Payments.Tests.Support;

/// <summary>
/// The canned booking backend (CH4, "Rules"): an implementation of the booking side of the port. A test says what it
/// answers, and reads what it was asked. It keeps CH4 R33 as every backend does: a booking it holds is answered booked
/// again, whatever the test then says, and is never made twice.
/// </summary>
public sealed class CannedBookingBackend : IBackendBooking
{
    private readonly Lock _gate = new();
    private readonly List<BookingRequest> _asked = [];
    private readonly Dictionary<BookingReference, BookingRequest> _held = [];
    private int _inside;
    private int _mostAtOnce;

    /// <summary>What it answers for a booking it does not hold. It books when a test says nothing.</summary>
    public BookingAnswer Answer { get; set; } = new BookingAnswer.Booked();

    /// <summary>When set, asked first what is answered for a booking it does not hold. Null leaves it to <see cref="Answer"/>.</summary>
    public Func<BookingRequest, BookingAnswer?>? AnswerTo { get; set; }

    /// <summary>When set, awaited before it decides anything: a test can keep a call waiting, read the store, or throw.</summary>
    public Func<BookingRequest, CancellationToken, Task>? Before { get; set; }

    /// <summary>When set, awaited after the booking was made or refused, and before the answer is given.</summary>
    public Func<BookingRequest, CancellationToken, Task>? After { get; set; }

    /// <summary>What it was asked, in order.</summary>
    public IReadOnlyList<BookingRequest> Asked
    {
        get
        {
            lock (_gate)
            {
                return [.. _asked];
            }
        }
    }

    /// <summary>The bookings it holds.</summary>
    public IReadOnlyCollection<BookingRequest> Held
    {
        get
        {
            lock (_gate)
            {
                return [.. _held.Values];
            }
        }
    }

    /// <summary>The most calls it was ever inside of at once.</summary>
    public int MostAtOnce => Volatile.Read(ref _mostAtOnce);

    /// <summary>
    /// For <see cref="Before"/>: says that it is inside, waits until it is cut off, and then fails as an adapter does that does not say
    /// that it was cut off: with an exception that is no cancellation.
    /// </summary>
    public static Func<BookingRequest, CancellationToken, Task> FailsWhenCutOff(TaskCompletionSource inside) => async (_, token) =>
    {
        inside.TrySetResult();
        try
        {
            await Task.Delay(Timeout.Infinite, token);
        }
        catch (OperationCanceledException)
        {
            throw new InvalidOperationException("The canned backend fails as it is cut off.");
        }
    };

    public async Task<BookingAnswer> Book(BookingRequest booking, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _asked.Add(booking);
            _mostAtOnce = Math.Max(_mostAtOnce, ++_inside);
        }

        try
        {
            if (Before is { } before)
            {
                await before(booking, cancellationToken);
            }

            var answer = Decide(booking);
            if (After is { } after)
            {
                await after(booking, cancellationToken);
            }

            return answer;
        }
        finally
        {
            lock (_gate)
            {
                _inside--;
            }
        }
    }

    private BookingAnswer Decide(BookingRequest booking)
    {
        lock (_gate)
        {
            if (_held.TryGetValue(booking.Reference, out var held))
            {
                return held == booking ? new BookingAnswer.Booked() : new BookingAnswer.TryAgainLater("the reference holds another booking");
            }

            var answer = AnswerTo?.Invoke(booking) ?? Answer;
            if (answer is BookingAnswer.Booked)
            {
                _held.Add(booking.Reference, booking);
            }

            return answer;
        }
    }
}
