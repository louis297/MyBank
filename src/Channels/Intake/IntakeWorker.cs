using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Channels.Store;
using MyBank.Payments;
using MyBank.Platform;

namespace MyBank.Channels.Intake;

/// <summary>What intake asks of a backend: an account's activity, and the business date (CH8 R12 and R35).</summary>
public sealed record IntakeBackend(IBackendActivity Activity, IBackendBusinessDate BusinessDate);

/// <summary>
/// Intake in bank-worker (CH2 R32 and R49): at each tick, one run for each feed of the store, a stopped feed included,
/// at most so many at once. The first tick is when the host has started; the next begins one interval after the one
/// before it has ended. With no backend it runs no tick, and says so once, for completion too (CH4 R48).
/// </summary>
public sealed class IntakeWorker(
    ModuleContexts<ChannelsDbContext> contexts,
    IntakeBackend? backend,
    IKnownBookings bookings,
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
            _logger.LogWarning("There is no backend: until one is configured, intake runs no tick, no payment instruction is completed, and no settlement window is carried out.");
            return;
        }

        try
        {
            await lifetime.Started(stoppingToken);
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

    /// <summary>One run for each feed of the store, at most so many at once. A run that fails ends neither the tick nor the host.</summary>
    private async Task Tick(IntakeBackend backend, CancellationToken stoppingToken)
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
                await new IntakeRun(contexts, backend.Activity, bookings, time, _runLogger, alerts).Run(feedId, businessDate: null, token);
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
