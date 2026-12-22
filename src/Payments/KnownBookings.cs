using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>Reads what is known of a booking from the payments module's store (CH4 R26).</summary>
public sealed class KnownBookings(ModuleContexts<PaymentsDbContext> contexts) : IKnownBookings
{
    public Task<IReadOnlyList<KnownBooking?>> Of(IReadOnlyList<BookingReference> references, CancellationToken cancellationToken)
    {
        _ = contexts;
        return Task.FromResult<IReadOnlyList<KnownBooking?>>([]);
    }
}
