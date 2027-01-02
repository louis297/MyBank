using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Store;
using MyBank.Payments;
using MyBank.Platform;

namespace MyBank.Channels.Backend;

/// <summary>
/// The booking gate of a host that has a backend (CO2 R18): closed while a live feed of the store is in another backend than the host's. It is one read of the
/// store, with no lock, made at each question.
/// </summary>
public sealed class FeedsGate(ModuleContexts<ChannelsDbContext> contexts, HostBackend backend) : IBookingGate
{
    public async Task<bool> IsOpen(CancellationToken cancellationToken)
    {
        await using var store = contexts.Create();
        return !await store.FeedsInAnotherBackend(backend.Name).AnyAsync(cancellationToken);
    }
}
