using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Intake;
using MyBank.Primitives;

namespace MyBank.Channels.Backend;

/// <summary>
/// The backend watch (CH9 R27 and R29): it asks the port for the business date when the host has started, and again one
/// interval after each answer, and reports it. It keeps the last date and whether the last question was answered, in
/// memory alone, and nothing in the bank decides by them (ADR 0003 point 17).
/// </summary>
public sealed class BackendWatch : BackgroundService
{
    /// <summary>The gauge of the last business date, as the whole number yyyyMMdd.</summary>
    public const string BusinessDateGauge = "mybank.channels.backend.business_date";

    private readonly IBackendBusinessDate _backend;
    private readonly BackendWatchSettings _settings;
    private readonly TimeProvider _time;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<BackendWatch> _logger;
    private volatile Seen _seen = new(Date: null, Answered: null);

    public BackendWatch(
        IBackendBusinessDate backend,
        BackendWatchSettings settings,
        TimeProvider time,
        IMeterFactory meters,
        IHostApplicationLifetime lifetime,
        ILogger<BackendWatch> logger)
    {
        _backend = backend;
        _settings = settings;
        _time = time;
        _lifetime = lifetime;
        _logger = logger;
        meters.Create(FeedAlerts.MeterName).CreateObservableGauge(BusinessDateGauge, Measure, description: "The backend's business date, as yyyyMMdd.");
    }

    /// <summary>The last business date the backend gave, or none yet.</summary>
    public BusinessDate? BusinessDate => _seen.Date;

    /// <summary>Whether the last question was answered. It is not until the first one has ended.</summary>
    public bool Answered => _seen.Answered == true;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await _lifetime.Started(stoppingToken);
            while (true)
            {
                await Ask(stoppingToken);
                _logger.LogDebug("The backend watch waits {Interval} for its next question.", _settings.Interval);
                await Task.Delay(_settings.Interval, _time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>One question. An exception from the port is a question that was not answered, and ends nothing (R27).</summary>
    private async Task Ask(CancellationToken stoppingToken)
    {
        var before = _seen;
        BusinessDateAnswer answer;
        try
        {
            answer = await _backend.CurrentBusinessDate(stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogError(error, "The backend failed while asked for its business date.");
            _seen = before with { Answered = false };
            return;
        }

        switch (answer)
        {
            case BusinessDateAnswer.Found found:
                _seen = new Seen(found.Date, Answered: true);
                Report(before, found.Date);
                break;

            case BusinessDateAnswer.Unreachable unreachable:
                _seen = before with { Answered = false };
                if (before.Answered != false)
                {
                    _logger.LogWarning("The backend did not give its business date: {Reason}.", unreachable.Reason);
                }

                break;

            default:
                throw new InvalidOperationException($"The port gave an answer of the kind {answer.GetType().Name}.");
        }
    }

    /// <summary>Logs what an answer changed, and nothing for one that changed nothing (R29).</summary>
    private void Report(Seen before, BusinessDate date)
    {
        if (before.Answered == false)
        {
            _logger.LogInformation("The backend answers again.");
        }

        if (before.Date is not { } last)
        {
            _logger.LogInformation("The backend's business date is {BusinessDate}.", date);
        }
        else if (date > last)
        {
            _logger.LogInformation("The backend's business date moved from {LastBusinessDate} to {BusinessDate}.", last, date);
        }
        else if (date < last)
        {
            _logger.LogWarning("The backend's business date moved back, from {LastBusinessDate} to {BusinessDate}.", last, date);
        }
    }

    private IEnumerable<Measurement<int>> Measure()
    {
        if (_seen.Date is { } date)
        {
            var day = date.ToDateOnly();
            yield return new Measurement<int>((day.Year * 10_000) + (day.Month * 100) + day.Day);
        }
    }

    /// <summary>What the watch keeps: the last date, and whether the last question was answered, or null before one has ended.</summary>
    private sealed record Seen(BusinessDate? Date, bool? Answered);
}
