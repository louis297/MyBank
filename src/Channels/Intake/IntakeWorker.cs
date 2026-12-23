using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Store;
using MyBank.Payments;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Intake;

/// <summary>What intake asks of a backend: an account's activity, and the business date (CH8 R12 and R35).</summary>
public sealed record IntakeBackend(IBackendActivity Activity, IBackendBusinessDate BusinessDate);

/// <summary>
/// Intake in bank-worker (CH2 R32 and R49): at each tick, one run for each live feed of the store, a stopped feed included,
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
    BusinessDateTaking dates,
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

    /// <summary>
    /// One run for each live feed of the store, at most so many at once. A run that fails ends neither the tick nor the host. The
    /// business date is asked for once, before the first run reads any activity, and every run is given it (CH8 R12), when the bank
    /// takes it as right (CH10 R32).
    /// </summary>
    private async Task Tick(IntakeBackend backend, CancellationToken stoppingToken)
    {
        List<int> feeds;
        try
        {
            await using var context = contexts.Create();
            feeds = await context.LiveFeeds.AsNoTracking().OrderBy(feed => feed.FeedId).Select(feed => feed.FeedId).ToListAsync(stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogError(error, "Intake could not read the feeds of the store. The next tick tries again.");
            return;
        }

        alerts.Keep(feeds);
        var businessDate = await CurrentBusinessDate(backend.BusinessDate, stoppingToken) is { } given ? await dates.Take(given, stoppingToken) : null;
        var options = new ParallelOptions { MaxDegreeOfParallelism = settings.MaxConcurrentRuns, CancellationToken = stoppingToken };
        await Parallel.ForEachAsync(feeds, options, async (feedId, token) =>
        {
            try
            {
                await new IntakeRun(contexts, backend.Activity, bookings, time, _runLogger, alerts).Run(feedId, businessDate, token);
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

    /// <summary>The backend's business date, or null when it gives none now: the runs of the tick then end no date.</summary>
    private async Task<BusinessDate?> CurrentBusinessDate(IBackendBusinessDate backend, CancellationToken stoppingToken)
    {
        BusinessDateAnswer answer;
        try
        {
            answer = await backend.CurrentBusinessDate(stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogError(error, "The backend failed while intake asked for its business date. No date ends in this tick.");
            return null;
        }

        switch (answer)
        {
            case BusinessDateAnswer.Found found:
                return found.Date;

            case BusinessDateAnswer.Unreachable unreachable:
                _logger.LogWarning("The backend did not give intake its business date: {Reason}. No date ends in this tick.", unreachable.Reason);
                return null;

            default:
                throw new InvalidOperationException($"The port gave an answer of the kind {answer.GetType().Name}.");
        }
    }
}
