using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>What setting the first business date gave (CL1 R10).</summary>
public abstract record SetFirstBusinessDateOutcome
{
    private SetFirstBusinessDateOutcome()
    {
    }

    /// <summary>The new core has its first business date from now on.</summary>
    public sealed record Set(BusinessDate Date, CalendarMode Mode) : SetFirstBusinessDateOutcome;

    /// <summary>It had this date in this mode before.</summary>
    public sealed record AlreadySet(BusinessDate Date, CalendarMode Mode) : SetFirstBusinessDateOutcome;

    /// <summary>It has another first business date, or another mode: those that are given. Neither changes.</summary>
    public sealed record SetOtherwise(BusinessDate Date, CalendarMode Mode) : SetFirstBusinessDateOutcome;

    /// <summary>The real calendar has not reached the date.</summary>
    public sealed record LaterThanCalendar(DateOnly CalendarDate) : SetFirstBusinessDateOutcome;

    /// <summary>The store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : SetFirstBusinessDateOutcome;
}

/// <summary>
/// The step that sets the first business date of an empty core, with its calendar mode (CL1 R10). A core that has none has never
/// been changed, since every change takes the business date first. No schema script, no host and no setting runs the step.
/// </summary>
public sealed class FirstBusinessDateSetting(ModuleTransactions transactions, BankTimeZone zone, TimeProvider time, ILogger<FirstBusinessDateSetting> logger)
{
    /// <param name="date">The first business date.</param>
    /// <param name="mode">The calendar mode. None is the real calendar.</param>
    /// <param name="setBy">The name of who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<SetFirstBusinessDateOutcome> Set(BusinessDate date, CalendarMode? mode, string setBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {zone} {time} {logger}");
}
