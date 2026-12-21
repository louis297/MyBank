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
    private readonly ModuleContexts<ChannelsDbContext> _contexts = contexts;
    private readonly IBackendActivity? _backend = backend;
    private readonly IntakeSettings _settings = settings;
    private readonly TimeProvider _time = time;
    private readonly FeedAlerts _alerts = alerts;
    private readonly IHostApplicationLifetime _lifetime = lifetime;
    private readonly ILoggerFactory _loggers = loggers;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
