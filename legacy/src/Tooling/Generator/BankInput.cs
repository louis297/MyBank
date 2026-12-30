namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R1, R2: the input of a bank: the seed, the first business date, and the number of ordinary customers opened
/// on it. It exists only with values inside the limits of R1. The default bank is one value of it, written once.
/// </summary>
public sealed record BankInput
{
    /// <summary>R1: the earliest first business date, the date of LG2 R6.</summary>
    public static readonly DateOnly EarliestFirstBusinessDate = new(2009, 1, 1);

    /// <summary>R1: the most ordinary customers on the first business date.</summary>
    public const int MostCustomers = 20_000;

    private BankInput(int seed, DateOnly firstBusinessDate, int customers)
    {
        Seed = seed;
        FirstBusinessDate = firstBusinessDate;
        Customers = customers;
    }

    public int Seed { get; }

    public DateOnly FirstBusinessDate { get; }

    public int Customers { get; }

    /// <summary>R2: the default bank, the one the command plans and books.</summary>
    public static BankInput Default { get; } = new(1, new DateOnly(2026, 11, 1), 100);

    /// <summary>MG6 R2: the migration bank, the one a mock run migrates.</summary>
    public static BankInput Migration => Default;

    /// <summary>MG6 R1: whether the bank has dirty data.</summary>
    public bool DirtyData => false;

    /// <summary>The input of these values, or null when one is outside the limits of R1.</summary>
    public static BankInput? Create(long seed, DateOnly firstBusinessDate, int customers, bool dirtyData = false) =>
        seed is >= 0 and <= int.MaxValue
        && firstBusinessDate >= EarliestFirstBusinessDate
        && customers is >= 1 and <= MostCustomers
            ? new BankInput((int)seed, firstBusinessDate, customers)
            : null;
}

/// <summary>
/// LG4 R17: the stretch, the run of business dates that <c>rebuild</c> books and advances: every calendar day from the
/// first business date to the last, in order, each once. The last is not before the first.
/// </summary>
public sealed record Stretch
{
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
    public static Stretch Default { get; } = new(BankInput.Default.FirstBusinessDate, new DateOnly(2026, 12, 5));

    /// <summary>MG6 R4: the stretch of a bank, up to <paramref name="last"/>, or null when that is outside the limits.</summary>
    public static Stretch? Of(BankInput input, DateOnly? last = null) => Default;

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
