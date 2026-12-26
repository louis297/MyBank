using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The rule of dormancy (PE5 R6 and R9): on which business date an account that no customer uses becomes dormant, and what the change of state says
/// that EOD makes of it. It counts business dates by the calendar, and reads no balance, no hold and no account freeze.
/// </summary>
public static class Dormancy
{
    /// <summary>The dormancy date: the business date in whose close the account becomes dormant when nothing happens before. Null when there is no period.</summary>
    /// <param name="unusedSince">The business date since which the account is unused.</param>
    /// <param name="period">The dormancy period of its product, or null for an account with no product and for a product that sets none.</param>
    public static BusinessDate? DateOf(BusinessDate unusedSince, DormancyPeriod? period) => period is null ? null : unusedSince.AddDays(period.Days);

    /// <summary>Whether an account is due on a business date: it is open, and the date is not before its dormancy date.</summary>
    /// <param name="state">The state of the account.</param>
    /// <param name="dormancyDate">Its dormancy date, or null when it has none.</param>
    /// <param name="on">The business date.</param>
    public static bool IsDue(AccountState state, BusinessDate? dormancyDate, BusinessDate on) => state == AccountState.Open && dormancyDate <= on;

    /// <summary>
    /// The request id of the change by which EOD makes an account dormant for a business date. No other change has it. Throws for an account id of more
    /// than 16 digits, which makes none.
    /// </summary>
    public static RequestId RequestOf(BusinessDate date, AccountId account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return RequestId.Of($"{RequestsOf(date)}{account}");
    }

    /// <summary>What the request id of every such change for a business date begins with, and that of no other change of state.</summary>
    public static string RequestsOf(BusinessDate date) => $"{RequestId.PrefixOfEod}DOR-{date}-";

    /// <summary>The stated reason of that change: by which date and by which period the rule decided.</summary>
    public static StatedReason ReasonOf(BusinessDate unusedSince, DormancyPeriod period)
    {
        ArgumentNullException.ThrowIfNull(period);
        return StatedReason.Of($"Unused since {unusedSince}, for {period} business dates.");
    }
}
