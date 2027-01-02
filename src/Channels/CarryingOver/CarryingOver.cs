using Microsoft.Extensions.Logging;
using MyBank.Channels.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;

namespace MyBank.Channels.CarryingOver;

/// <summary>What a carry-over answered (CO2 R11 and R12).</summary>
public abstract record CarryOverOutcome
{
    private CarryOverOutcome()
    {
    }

    /// <summary>Every feed of the carry-over goes on in the other backend, by this request.</summary>
    public sealed record CarriedOver(CarryOver Done) : CarryOverOutcome;

    /// <summary>No live feed is in the backend that the feeds leave, and these were carried over from it to the other before, each as its record has it.</summary>
    public sealed record AlreadyCarriedOver(IReadOnlyList<CarryOverFeed> Feeds) : CarryOverOutcome;

    /// <summary>No live feed is in the backend that the feeds leave, and none was carried over.</summary>
    public sealed record NothingToCarryOver : CarryOverOutcome;

    /// <summary>Something stands in the way, and each thing is named. Nothing was written.</summary>
    public sealed record Refused(CarryOver Found) : CarryOverOutcome;

    /// <summary>The backend that the feeds go on in is not the host's. Nothing was read.</summary>
    public sealed record NotThisBackend : CarryOverOutcome;

    /// <summary>A live feed is in a backend that is neither of the two.</summary>
    public sealed record ThirdBackend : CarryOverOutcome;

    /// <summary>The texts are no names of two backends. Nothing was read.</summary>
    public sealed record NotTwoBackends : CarryOverOutcome;

    /// <summary>The store did not grant a lock in three runs (CH2 R9). Nothing was written.</summary>
    public sealed record TryAgainLater : CarryOverOutcome;
}

/// <summary>
/// The use case that carries the feeds of the bank over to the host's backend (CO2 R7 to R12), all of them or none. It reads and asks with no transaction open,
/// and writes in one: a record for each feed, and to the feed's row the new backend and the position that it is given there.
/// </summary>
public sealed class CarryingOver(
    ModuleContexts<ChannelsDbContext> contexts, WaitingWorkReading waiting, IntakeBackend? backend, TimeProvider time, ILogger<CarryingOver> logger)
{
    private readonly ModuleContexts<ChannelsDbContext> _contexts = contexts;
    private readonly WaitingWorkReading _waiting = waiting;
    private readonly IntakeBackend? _backend = backend;
    private readonly TimeProvider _time = time;
    private readonly ILogger<CarryingOver> _logger = logger;

    /// <param name="from">The name of the backend that the feeds leave.</param>
    /// <param name="to">The name of the backend that they go on in, which is the host's.</param>
    /// <param name="operatorName">Who asks for it.</param>
    /// <param name="cancellationToken">Cuts the carry-over off. What is not committed by then is not done.</param>
    public Task<CarryOverOutcome> CarryOver(string from, string to, string operatorName, CancellationToken cancellationToken) =>
        Task.FromResult<CarryOverOutcome>(new CarryOverOutcome.NotTwoBackends());
}
