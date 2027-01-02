using System.Collections.Concurrent;
using System.Threading.Channels;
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

/// <summary>What intake asks of a backend, and a carry-over too (CO2 R10): an account's activity, and the business date (CH8 R12 and R35).</summary>
public sealed record IntakeBackend(IBackendActivity Activity, IBackendBusinessDate BusinessDate);

/// <summary>
/// Intake in bank-worker (CH2 R32 and R49; CH11 R1 to R6): each tick asks for one run for each live feed of the store, a stopped
/// feed included, and waits for none. A feed whose run has not ended is passed over. So many runs at most go on at once, whichever
/// ticks asked for them, in the order in which they were asked for. A feed that is in another backend than the host's gets no run (CO2 R4). The first tick is when the host has started; the next begins
/// one interval after the one before it has ended. With no backend it runs no tick, and says so once, for completion too (CH4 R48).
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

    /// <summary>The runs that were asked for and have no slot yet, the one that was asked for first at the front.</summary>
    private readonly Channel<AskedRun> _waiting = Channel.CreateUnbounded<AskedRun>();

    /// <summary>
    /// The run of each feed that this worker asked for and that has not ended, by the feed's id. It is what the worker knows, and no
    /// lock: between two workers the lock of the run decides (CH2 R33).
    /// </summary>
    private readonly ConcurrentDictionary<int, AskedRun> _asked = new();

    /// <summary>How many feeds in another backend this worker has told of (CO2 R23). It is in no store.</summary>
    private int _toldInAnother;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (backend is null)
        {
            _logger.LogWarning("There is no backend: until one is configured, intake runs no tick, no payment instruction is completed, and no settlement window is carried out.");
            return;
        }

        // The host stops its work one after the other. Intake ends its own as soon as the host is asked, not when its turn comes.
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, lifetime.ApplicationStopping);
        var slots = Enumerable.Range(0, settings.MaxConcurrentRuns).Select(_ => Slot(backend, stopping.Token)).ToList();
        try
        {
            await lifetime.Started(stopping.Token);
            while (true)
            {
                var runs = await Tick(backend, stopping.Token);
                _logger.LogDebug("Intake asked for {Runs} runs, and waits {Interval} for its next tick.", runs, settings.Interval);
                await Task.Delay(settings.Interval, time, stopping.Token);
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        finally
        {
            await stopping.CancelAsync();
            await Task.WhenAll(slots);
        }
    }

    /// <summary>
    /// Asks for one run for each live feed of the store but those whose run has not ended, and gives back for how many. The
    /// business date is asked for once, before any of the runs reads activity, and each of them is given it (CH8 R12), when the bank
    /// takes it as right (CH10 R32). A feed that is in another backend than the host's is passed over, and while there is one no business
    /// date is asked for or taken: that of a backend that the bank's feeds have not gone on in is not the bank's (CO2 R4).
    /// </summary>
    private async Task<int> Tick(IntakeBackend backend, CancellationToken stopping)
    {
        List<LiveFeed> live;
        try
        {
            await using var context = contexts.Create();
            live = await context.LiveFeeds.AsNoTracking().OrderBy(feed => feed.FeedId).Select(feed => new LiveFeed(feed.FeedId, feed.AccountNumber, feed.Backend)).ToListAsync(stopping);
        }
        // A failure is logged also once the host was asked to stop. Only the stop itself is not one: the wait after the tick ends the work then.
        catch (Exception error) when (error is not OperationCanceledException || !stopping.IsCancellationRequested)
        {
            _logger.LogError(error, "Intake could not read the feeds of the store. The next tick tries again.");
            return 0;
        }

        var feeds = live.FindAll(feed => feed.Backend is null || string.Equals(feed.Backend, backend.Activity.Name, StringComparison.Ordinal));
        TellOfThoseInAnother(live.Except(feeds).ToList(), backend.Activity.Name);
        alerts.Keep(feeds.ConvertAll(feed => feed.FeedId));
        var businessDate = feeds.Count == live.Count && await CurrentBusinessDate(backend.BusinessDate, stopping) is { } given ? await dates.Take(given, stopping) : null;
        return feeds.Count(feed => Ask(feed, businessDate));
    }

    /// <summary>Tells of the feeds in another backend when it first finds them, when their number changes, and when it finds none again (CO2 R23).</summary>
    private void TellOfThoseInAnother(IReadOnlyCollection<LiveFeed> inAnother, string backend)
    {
        if (inAnother.Count == _toldInAnother)
        {
            return;
        }

        _toldInAnother = inAnother.Count;
        if (inAnother.Count == 0)
        {
            _logger.LogInformation("Every feed is in the host's backend {Backend}, or in none yet: intake passes none over, and takes the business date again.", backend);
            return;
        }

        _logger.LogWarning(
            "{Feeds} of the feeds are in {Other} and not in the host's backend {Backend}: intake passes them over, and takes no business date.",
            inAnother.Count, string.Join(" and ", inAnother.Select(feed => feed.Backend).Distinct().Order(StringComparer.Ordinal)), backend);
    }

    /// <summary>Asks for a run for the feed, or passes the feed over when the run before it has not ended (CH11 R2 and R5).</summary>
    private bool Ask(LiveFeed feed, BusinessDate? businessDate)
    {
        var run = new AskedRun(feed.FeedId, businessDate, time.GetUtcNow());
        var known = _asked.GetOrAdd(feed.FeedId, run);
        if (!ReferenceEquals(known, run))
        {
            _logger.LogWarning(
                "The feed of {Account} is passed over at this tick: the run that was asked for at {AskedAt} still {Stands}.",
                feed.Account, InstantText.Of(known.AskedAt), known.GoesOn ? "goes on" : "waits for a slot");
            return false;
        }

        return _waiting.Writer.TryWrite(run);
    }

    /// <summary>
    /// One of the slots (CH11 R3): takes the run that has waited longest, sees it to its end, and takes the next, until the host is
    /// asked to stop. A run that waits then is not started. A run that fails ends neither the slot nor the host.
    /// </summary>
    private async Task Slot(IntakeBackend backend, CancellationToken stopping)
    {
        try
        {
            while (true)
            {
                var run = await _waiting.Reader.ReadAsync(stopping);
                run.GoesOn = true;
                try
                {
                    await new IntakeRun(contexts, backend.Activity, bookings, time, _runLogger, alerts).Run(run.FeedId, run.BusinessDate, stopping);
                }
                catch (Exception error) when (error is not OperationCanceledException || !stopping.IsCancellationRequested)
                {
                    _logger.LogError(error, "The run of intake for the feed {FeedId} failed. The next tick runs it again.", run.FeedId);
                }
                finally
                {
                    _asked.TryRemove(run.FeedId, out _);
                    _logger.LogDebug("The run of intake for the feed {FeedId} has ended.", run.FeedId);
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
    }

    /// <summary>The backend's business date, or null when it gives none now: the runs of the tick then end no date.</summary>
    private async Task<BusinessDate?> CurrentBusinessDate(IBackendBusinessDate backend, CancellationToken stopping)
    {
        BusinessDateAnswer answer;
        try
        {
            answer = await backend.CurrentBusinessDate(stopping);
        }
        catch (Exception error) when (error is not OperationCanceledException || !stopping.IsCancellationRequested)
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

    private sealed record LiveFeed(int FeedId, string Account, string? Backend);

    /// <summary>A run that a tick asked for, with the business date that the tick took as right, or none (CH11 R4).</summary>
    private sealed class AskedRun(int feedId, BusinessDate? businessDate, DateTimeOffset askedAt)
    {
        private volatile bool _goesOn;

        public int FeedId { get; } = feedId;

        public BusinessDate? BusinessDate { get; } = businessDate;

        public DateTimeOffset AskedAt { get; } = askedAt;

        /// <summary>Whether it has a slot. Until it has one, it waits.</summary>
        public bool GoesOn
        {
            get => _goesOn;
            set => _goesOn = value;
        }
    }
}
