using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Intake;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Backend;

/// <summary>
/// The backend watch (CH9 R27 and R29, CH7 R25 and R27): it asks the port for the business date when the host has started, and again one
/// interval after each answer, and reports it. It keeps the last date, whether the last question was answered, and
/// since when, in memory alone, and nothing in the bank decides by them (ADR 0003 point 17).
/// </summary>
public sealed class BackendWatch : BackgroundService
{
    /// <summary>The gauge of the last business date, as the whole number yyyyMMdd.</summary>
    public const string BusinessDateGauge = "mybank.channels.backend.business_date";

    /// <summary>The gauge of whether the last question was answered: 1 or 0.</summary>
    public const string ReachableGauge = "mybank.channels.backend.reachable";

    /// <summary>The gauge of the whole seconds since the last answer.</summary>
    public const string LastAnswerAgeGauge = "mybank.channels.backend.last_answer.age";

    private readonly IBackendBusinessDate _backend;
    private readonly BackendWatchSettings _settings;
    private readonly TimeProvider _time;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<BackendWatch> _logger;
    private volatile BackendPicture _seen = BackendPicture.Unknown;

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
        var meter = meters.Create(FeedAlerts.MeterName);
        meter.CreateObservableGauge(BusinessDateGauge, () => Measure(DateNumber()), description: "The backend's business date, as yyyyMMdd.");
        meter.CreateObservableGauge(ReachableGauge, () => Measure(Reachable()), description: "Whether the backend answered the last question: 1 or 0.");
        meter.CreateObservableGauge(LastAnswerAgeGauge, () => Measure((int?)_seen.SecondsSinceAnswer(_time.GetUtcNow())), unit: "s", description: "How long ago the backend last answered.");
    }

    /// <summary>What the watch has seen of the backend.</summary>
    public BackendPicture Picture => _seen;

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
        // A failure is logged also once the host was asked to stop. Only the stop itself is not one: the wait that follows ends the watch then.
        catch (Exception error) when (error is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            _logger.LogError(error, "The backend failed while asked for its business date.");
            _seen = before.AfterNoAnswer(_time.GetUtcNow());
            return;
        }

        switch (answer)
        {
            case BusinessDateAnswer.Found found:
                _seen = before.AfterAnswer(found.Date, _time.GetUtcNow());
                Report(before, found.Date);
                break;

            case BusinessDateAnswer.Unreachable unreachable:
                _seen = before.AfterNoAnswer(_time.GetUtcNow());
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
    private void Report(BackendPicture before, BusinessDate date)
    {
        if (before.UnansweredSince is { } since)
        {
            _logger.LogInformation("The backend answers again. It had given no answer since {UnreachableSince}.", InstantText.Of(since));
        }

        if (before.BusinessDate is not { } last)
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

    private int? DateNumber() => _seen.BusinessDate?.ToDateOnly() is { } day ? (day.Year * 10_000) + (day.Month * 100) + day.Day : null;

    private int? Reachable() => _seen.Answered is { } answered ? (answered ? 1 : 0) : null;

    /// <summary>What a gauge gives: its value, or nothing when it has none.</summary>
    private static IEnumerable<Measurement<int>> Measure(int? value) => value is { } given ? [new Measurement<int>(given)] : [];
}
