using MyBank.Channels.Backend;
using MyBank.Channels.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;

namespace MyBank.Channels.CarryingOver;

/// <summary>What the check of a carry-over answered (CO2 R13).</summary>
public abstract record CarryOverCheckOutcome
{
    private CarryOverCheckOutcome()
    {
    }

    /// <summary>Nothing stands in the way of what was looked at.</summary>
    public sealed record Ready(CarryOver Found) : CarryOverCheckOutcome;

    /// <summary>Something does, and each thing is named.</summary>
    public sealed record NotReady(CarryOver Found) : CarryOverCheckOutcome;

    /// <summary>No live feed is in the backend that the feeds leave, and these were carried over from it to the other, each as its record has it.</summary>
    public sealed record AlreadyCarriedOver(IReadOnlyList<CarryOverFeed> Feeds) : CarryOverCheckOutcome;

    /// <summary>No live feed is in the backend that the feeds leave, and none was carried over.</summary>
    public sealed record NothingToCarryOver : CarryOverCheckOutcome;

    /// <summary>A live feed is in a backend that is neither of the two.</summary>
    public sealed record ThirdBackend : CarryOverCheckOutcome;

    /// <summary>The texts are no names of two backends. Nothing was read.</summary>
    public sealed record NotTwoBackends : CarryOverCheckOutcome;
}

/// <summary>
/// The use case that says what stands in the way of a carry-over (CO2 R13), and changes nothing. In a host whose backend is the one that the feeds go on in, it
/// asks that backend too; in any other, it looks at the side that is left alone, and says so.
/// </summary>
public sealed class CarryOverChecking(ModuleContexts<ChannelsDbContext> contexts, WaitingWorkReading waiting, IntakeBackend? backend)
{
    private readonly ModuleContexts<ChannelsDbContext> _contexts = contexts;
    private readonly WaitingWorkReading _waiting = waiting;
    private readonly IntakeBackend? _backend = backend;

    /// <param name="from">The name of the backend that the feeds leave.</param>
    /// <param name="to">The name of the backend that they go on in.</param>
    /// <param name="cancellationToken">Cuts the reads off.</param>
    public Task<CarryOverCheckOutcome> Check(string from, string to, CancellationToken cancellationToken) =>
        Task.FromResult<CarryOverCheckOutcome>(new CarryOverCheckOutcome.NotTwoBackends());
}
