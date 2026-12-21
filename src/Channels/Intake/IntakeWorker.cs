using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Intake;

/// <summary>
/// Intake in bank-worker (CH2 R32 and R49): at each tick, one run for each feed of the store, a stopped feed included,
/// at most so many at once. The first tick is when the host has started; the next begins one interval after the one
/// before it has ended. With no backend it runs no tick, and says so once.
/// </summary>
public sealed class IntakeWorker(
    ModuleContexts<ChannelsDbContext> contexts,
    IBackendActivity? backend,
    IntakeSettings settings,
    TimeProvider time,
    FeedAlerts alerts,
    IHostApplicationLifetime lifetime,
    ILoggerFactory loggers) : BackgroundService
{
    private readonly ILogger _logger = loggers.CreateLogger<IntakeWorker>();
    private readonly ILogger<IntakeRun> _runLogger = loggers.CreateLogger<IntakeRun>();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (backend is null)
        {
            _logger.LogWarning("There is no backend: intake runs no tick until a backend is configured.");
            return;
        }

        try
        {
            await Started(stoppingToken);
            while (true)
            {
                await Tick(backend, stoppingToken);
                _logger.LogDebug("Intake waits {Interval} for its next tick.", settings.Interval);
                await Task.Delay(settings.Interval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Waits until the host has started: the first tick is then (R32).</summary>
    private async Task Started(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(stoppingToken);
    }

    /// <summary>One run for each feed of the store, at most so many at once. A run that fails ends neither the tick nor the host.</summary>
    private async Task Tick(IBackendActivity activity, CancellationToken stoppingToken)
    {
        List<int> feeds;
        try
        {
            await using var context = contexts.Create();
            feeds = await context.Feeds.AsNoTracking().OrderBy(feed => feed.FeedId).Select(feed => feed.FeedId).ToListAsync(stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogError(error, "Intake could not read the feeds of the store. The next tick tries again.");
            return;
        }

        var options = new ParallelOptions { MaxDegreeOfParallelism = settings.MaxConcurrentRuns, CancellationToken = stoppingToken };
        await Parallel.ForEachAsync(feeds, options, async (feedId, token) =>
        {
            try
            {
                await new IntakeRun(contexts, activity, time, _runLogger, alerts).Run(feedId, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                _logger.LogError(error, "The run of intake for the feed {FeedId} failed. The next tick runs it again.", feedId);
            }
        });
    }
}
