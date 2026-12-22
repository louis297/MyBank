using MyBank.Backends.Port.Domain;
using MyBank.Payments;
using MyBank.Payments.Domain;

namespace MyBank.Channels.Tests.Support;

/// <summary>For a test whose activity carries no booking reference. A page with none asks nothing (CH4 R43), so to be asked fails.</summary>
public sealed class NoBookings : IKnownBookings
{
    public Task<IReadOnlyList<KnownBooking?>> Of(IReadOnlyList<BookingReference> references, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Intake asked for a booking, and no page of this test has one.");
}

/// <summary>Stands before the payments module: a test reads what it was asked, and can be at work, or throw, before it answers.</summary>
public sealed class WatchedBookings(IKnownBookings payments) : IKnownBookings
{
    private readonly List<IReadOnlyList<BookingReference>> _asked = [];

    /// <summary>When set, awaited before every answer.</summary>
    public Func<Task>? Before { get; set; }

    /// <summary>What it was asked, one list for each call.</summary>
    public IReadOnlyList<IReadOnlyList<BookingReference>> Asked => _asked;

    public async Task<IReadOnlyList<KnownBooking?>> Of(IReadOnlyList<BookingReference> references, CancellationToken cancellationToken)
    {
        _asked.Add(references);
        if (Before is { } before)
        {
            await before();
        }

        return await payments.Of(references, cancellationToken);
    }
}
