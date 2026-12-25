using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Runs;

/// <summary>
/// A run of EOD for a business date (PE3 R13): the start of its close, each step of the list that has not ended for it, and the finish, which it
/// asks for only when it has seen of every step that it ended. A run that stopped at any place is taken up by the next run of the same date at
/// the first step that has not ended (R14): a run reads where it stands from the history and the record, and keeps nothing in memory.
/// </summary>
public sealed class EodRunning
{
    private readonly BusinessDateClosing _closing;
    private readonly RunRecord _record;
    private readonly EodSteps _steps;
    private readonly ILogger<EodRunning> _logger;

    public EodRunning(BusinessDateClosing closing, RunRecord record, EodSteps steps, ILogger<EodRunning> logger) =>
        (_closing, _record, _steps, _logger) = (closing, record, steps, logger);

    /// <summary>Makes the run of the business date, or goes on with it.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop.</param>
    /// <param name="cancellationToken">Cuts off what is under way.</param>
    public Task<EodRunOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) => throw new NotImplementedException();
}
