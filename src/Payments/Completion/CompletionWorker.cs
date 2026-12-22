using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Completion;

/// <summary>Completion in bank-worker (CH4 R24).</summary>
public sealed class CompletionWorker(
    ModuleContexts<PaymentsDbContext> contexts,
    Answering answering,
    CompletionSettings settings,
    TimeProvider time,
    IHostApplicationLifetime lifetime,
    ILogger<CompletionWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _ = (contexts, answering, settings, time, lifetime, logger);
        return Task.CompletedTask;
    }
}
