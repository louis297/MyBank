using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;

namespace MyBank.Payments;

/// <summary>What the payments module says of the bookings behind booking references (CH4 R26). Intake asks it (R43).</summary>
public interface IKnownBookings
{
    /// <summary>For each reference, in the order given, the booking it is of, or null when the payments module does not know it.</summary>
    Task<IReadOnlyList<KnownBooking?>> Of(IReadOnlyList<BookingReference> references, CancellationToken cancellationToken);
}
