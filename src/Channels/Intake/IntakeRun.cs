using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Intake;

/// <summary>How a run of intake ended.</summary>
public enum RunEnd
{
    /// <summary>The run took its pages in.</summary>
    Done,

    /// <summary>The feed's position was not the one the page was asked after: nothing was written (R35).</summary>
    FeedMoved,
}

/// <summary>
/// One run of intake over one feed (CH2 R34 and R35): it asks the port for the account's activity after the feed's
/// intake position, with no transaction open, and takes each page in, in one transaction of its own.
/// </summary>
public sealed class IntakeRun(
    ModuleContexts<ChannelsDbContext> contexts,
    IBackendActivity backend,
    TimeProvider time,
    ILogger<IntakeRun> logger,
    Func<string>? newEntryId = null)
{
    private readonly ModuleContexts<ChannelsDbContext> _contexts = contexts;
    private readonly IBackendActivity _backend = backend;
    private readonly TimeProvider _time = time;
    private readonly ILogger<IntakeRun> _logger = logger;
    private readonly Func<string> _newEntryId = newEntryId ?? EntryIds.New;

    public Task<RunEnd> Run(int feedId, CancellationToken cancellationToken) => throw new NotImplementedException();
}
