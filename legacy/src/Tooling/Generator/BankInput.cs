using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R1, R2 and MG6 R1, R2: the input of a bank: the seed, the first business date, the number of ordinary
/// customers opened on it, and whether the bank has dirty data. It exists only with values inside the limits of R1.
/// The default bank and the migration bank are two values of it, each written once.
/// </summary>
public sealed record BankInput
{
    /// <summary>R1: the earliest first business date, the date of LG2 R6.</summary>
    public static readonly DateOnly EarliestFirstBusinessDate = new(2009, 1, 1);

    /// <summary>MG6 R1: the earliest first business date of a bank with dirty data, which dates accounts up to 600 days before it.</summary>
    public static readonly DateOnly EarliestWithDirtyData = new(2011, 1, 1);

    /// <summary>R1: the most ordinary customers on the first business date.</summary>
    public const int MostCustomers = 20_000;

    private BankInput(int seed, DateOnly firstBusinessDate, int customers, bool dirtyData)
    {
        Seed = seed;
        FirstBusinessDate = firstBusinessDate;
        Customers = customers;
        DirtyData = dirtyData;
    }

    public int Seed { get; }

    public DateOnly FirstBusinessDate { get; }

    public int Customers { get; }

    /// <summary>MG6 R1: whether the bank has dirty data.</summary>
    public bool DirtyData { get; }

    /// <summary>MG6 R3, R32: the four values, as the input words that name this bank.</summary>
    public string Words =>
        string.Create(CultureInfo.InvariantCulture, $"seed={Seed} first={FirstBusinessDate:yyyy-MM-dd} customers={Customers} dirty={(DirtyData ? "yes" : "no")}");

    /// <summary>R2: the default bank, the one a command with no input word plans and books. It is clean.</summary>
    public static BankInput Default { get; } = new(1, new DateOnly(2026, 11, 1), 100, false);

    /// <summary>MG6 R2: the migration bank, the one a mock run migrates.</summary>
    public static BankInput Migration { get; } = new(1, new DateOnly(2026, 11, 1), 300, true);

    /// <summary>The input of these values, or null when one is outside the limits of R1.</summary>
    public static BankInput? Create(long seed, DateOnly firstBusinessDate, int customers, bool dirtyData = false) =>
        seed is >= 0 and <= int.MaxValue
        && firstBusinessDate >= Earliest(dirtyData)
        && customers is >= 1 and <= MostCustomers
            ? new BankInput((int)seed, firstBusinessDate, customers, dirtyData)
            : null;

    /// <summary>R1: the earliest first business date of a bank with or without dirty data.</summary>
    public static DateOnly Earliest(bool dirtyData) => dirtyData ? EarliestWithDirtyData : EarliestFirstBusinessDate;
}

/// <summary>
/// LG4 R17: the stretch, the run of business dates that <c>rebuild</c> books and advances: every calendar day from the
/// first business date to the last, in order, each once. The last is not before the first. It is no value of the input:
/// the plan does not depend on it (MG6 R4).
/// </summary>
public sealed record Stretch
{
    /// <summary>MG6 R4: the days after the first business date on which a stretch ends when no last business date is named.</summary>
    public const int UsualDays = 34;

    /// <summary>MG6 R4: the most days after the first business date on which a stretch can end.</summary>
    public const int MostDays = 399;

    private Stretch(DateOnly first, DateOnly last)
    {
        if (last < first)
        {
            throw new ArgumentException("The last business date of a stretch is not before its first.", nameof(last));
        }

        First = first;
        Last = last;
    }

    public DateOnly First { get; }

    public DateOnly Last { get; }

    /// <summary>The stretch of the default bank: from its first business date, 2026-11-01, to 2026-12-05.</summary>
    public static Stretch Default { get; } = Of(BankInput.Default)!;

    /// <summary>
    /// MG6 R4: the stretch of a bank, from its first business date to <paramref name="last"/>, or to the 34th day after
    /// the first when none is named. Null when the last is before the first or more than 399 days after it.
    /// </summary>
    public static Stretch? Of(BankInput input, DateOnly? last = null)
    {
        var first = input.FirstBusinessDate;
        var days = last is { } named ? named.DayNumber - first.DayNumber : UsualDays;
        return days is >= 0 and <= MostDays ? new Stretch(first, first.AddDays(days)) : null;
    }

    /// <summary>Every business date of the stretch, in order.</summary>
    public IEnumerable<DateOnly> Dates
    {
        get
        {
            for (var date = First; date <= Last; date = date.AddDays(1))
            {
                yield return date;
            }
        }
    }
}
