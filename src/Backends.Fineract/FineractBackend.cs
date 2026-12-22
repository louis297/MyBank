using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Fineract;

/// <summary>
/// The Fineract adapter: the backend port over Fineract's API, its reading side (CH9) and its booking side (CH4 R35 to
/// R41). It remembers nothing from one call to the next (CH9 R5).
/// </summary>
public sealed class FineractBackend : IBackendActivity, IBackendBusinessDate, IBackendBooking, IDisposable
{
    /// <summary>The name of this backend, in the configuration and in every source reference (R1).</summary>
    public const string BackendName = "fineract";

    private readonly FineractClient _client;
    private readonly FineractReads _reads;
    private readonly ActivityReading _activity;
    private readonly Booking _booking;

    /// <param name="settings">Where Fineract is, and as whom it is read.</param>
    /// <param name="time">The clock that the time limit of a request is measured by (R9).</param>
    /// <param name="warn">Writes a line to the host's log at level Warning: what the adapter has to say to a person (R5, R22).</param>
    /// <param name="error">Writes a line to the host's log at level Error: what a booking met that a person has to look at (CH4 R36 to R39).</param>
    public FineractBackend(FineractSettings settings, TimeProvider time, Action<string> warn, Action<string> error)
        : this(settings, time, warn, error, FineractClient.Sockets(), FineractClient.DefaultLimit)
    {
    }

    internal FineractBackend(FineractSettings settings, TimeProvider time, Action<string> warn, Action<string> error, HttpMessageHandler handler, TimeSpan limit)
    {
        _client = new FineractClient(settings, handler, time, limit);
        _reads = new FineractReads(_client);
        _activity = new ActivityReading(_reads, warn);
        _booking = new Booking(_client, _reads, error);
    }

    public string Name => BackendName;

    /// <summary>The account's journal after the position, or from its start, as a page of the port (R14, R20 to R25).</summary>
    public async Task<ActivityAnswer> ActivityAfter(AccountNumber account, IntakePosition? position, CancellationToken cancellationToken)
    {
        var after = JournalPosition.Of(position);
        try
        {
            return await _activity.After(account, after, cancellationToken);
        }
        catch (UnreachableException unreachable)
        {
            return new ActivityAnswer.Unreachable(unreachable.Message);
        }
    }

    /// <summary>Fineract's business date (R26). Never its COB date, and never a date of the calendar.</summary>
    public async Task<BusinessDateAnswer> CurrentBusinessDate(CancellationToken cancellationToken)
    {
        try
        {
            return new BusinessDateAnswer.Found(await _reads.BusinessDate(cancellationToken));
        }
        catch (UnreachableException unreachable)
        {
            return new BusinessDateAnswer.Unreachable(unreachable.Message);
        }
    }

    /// <summary>Asks Fineract for a booking, once for each booking reference (CH4 R35 to R39).</summary>
    public async Task<BookingAnswer> Book(BookingRequest booking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        try
        {
            return await _booking.Book(booking, cancellationToken);
        }
        catch (UnreachableException unreachable)
        {
            return new BookingAnswer.TryAgainLater(unreachable.Message);
        }
    }

    public void Dispose() => _client.Dispose();
}
