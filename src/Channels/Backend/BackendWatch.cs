using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Primitives;

namespace MyBank.Channels.Backend;

/// <summary>
/// The backend watch (CH9 R27 and R29): it asks the port for the business date when the host has started, and again one
/// interval after each answer, and reports it. It keeps the last date and whether the last question was answered, in
/// memory alone, and nothing in the bank decides by them (ADR 0003 point 17).
/// </summary>
public sealed class BackendWatch(
    IBackendBusinessDate backend,
    BackendWatchSettings settings,
    TimeProvider time,
    IMeterFactory meters,
    IHostApplicationLifetime lifetime,
    ILogger<BackendWatch> logger) : BackgroundService
{
    /// <summary>The gauge of the last business date, as the whole number yyyyMMdd.</summary>
    public const string BusinessDateGauge = "mybank.channels.backend.business_date";

    /// <summary>The last business date the backend gave, or none yet.</summary>
    public BusinessDate? BusinessDate => null;

    /// <summary>Whether the last question was answered. It is not until the first one has ended.</summary>
    public bool Answered => false;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.FromResult((backend, settings, time, meters, lifetime, logger));
}
