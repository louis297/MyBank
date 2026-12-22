using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Port;

/// <summary>
/// The booking side of the port (CH4 R30 to R33). For one booking reference a backend makes one booking, however often
/// it is asked for and by however many at once, and answers booked again when it is asked again.
/// </summary>
public interface IBackendBooking
{
    /// <summary>
    /// Asks the backend to make the booking, on its own business date. An exception that leaves this call is a fault of
    /// the adapter, not an answer (R32).
    /// </summary>
    Task<BookingAnswer> Book(BookingRequest booking, CancellationToken cancellationToken);
}
