using MyBank.Backends.Port.Domain;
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
    private readonly CarryOverGathering _gathering = new(contexts, waiting, backend);

    /// <param name="from">The name of the backend that the feeds leave.</param>
    /// <param name="to">The name of the backend that they go on in.</param>
    /// <param name="cancellationToken">Cuts the reads off.</param>
    public async Task<CarryOverCheckOutcome> Check(string from, string to, CancellationToken cancellationToken)
    {
        if (!AreTwoBackends(from, to))
        {
            return new CarryOverCheckOutcome.NotTwoBackends();
        }

        return await _gathering.Gather(from, to, cancellationToken) switch
        {
            Gathered.ThirdBackend => new CarryOverCheckOutcome.ThirdBackend(),
            Gathered.Nothing => new CarryOverCheckOutcome.NothingToCarryOver(),
            Gathered.Already already => new CarryOverCheckOutcome.AlreadyCarriedOver(already.Feeds),
            Gathered.Found { CarryOver: { IsReady: true } ready } => new CarryOverCheckOutcome.Ready(ready),
            Gathered.Found found => new CarryOverCheckOutcome.NotReady(found.CarryOver),
            var other => throw new InvalidOperationException($"The gathering gave an answer of the kind {other.GetType().Name}."),
        };
    }

    /// <summary>Whether the two texts are the names of two backends (R7): each in the form of CH2 R19, and not the same.</summary>
    internal static bool AreTwoBackends(string from, string to) =>
        SourceReference.IsBackend(from) && SourceReference.IsBackend(to) && !string.Equals(from, to, StringComparison.Ordinal);
}
