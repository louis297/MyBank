using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// The clock by which a business date comes to its end while a use case is at work: an hour before the date is due for so many reads, and the instant at which it is due
/// from then on. Whoever takes the business date reads it once.
/// </summary>
public sealed class MidnightClock(BankCalendar calendar, BusinessDate date, int reads) : TimeProvider
{
    private int _reads;

    public override DateTimeOffset GetUtcNow() => calendar.DueAt(date).AddHours(Interlocked.Increment(ref _reads) <= reads ? -1 : 0);
}
