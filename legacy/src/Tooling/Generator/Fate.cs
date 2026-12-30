namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R11: the fate of an ordinary account, the one kind of dirty data that a draw gives it, with what its rule draws
/// besides. An account has one at most, and only an ordinary account in use of a bank with dirty data has any.
/// </summary>
public abstract record Fate
{
    private Fate()
    {
    }

    /// <summary>What most accounts have.</summary>
    public static Fate None { get; } = new NoFate();

    private sealed record NoFate : Fate;

    /// <summary>R12: opened, with its customer and its one deposit, on a day long before the first business date, and never used since.</summary>
    public sealed record LongUnused(DateOnly Day) : Fate;

    /// <summary>
    /// R13: paid out and closed on a business date, with interest that was never posted; and, when
    /// <paramref name="InterestOn"/> is a date, asked for that interest then, which leaves it with a balance.
    /// </summary>
    public sealed record Closed(DateOnly On, DateOnly? InterestOn) : Fate;

    /// <summary>R14: blocked on a business date, and with no step after it.</summary>
    public sealed record Blocked(DateOnly On, AccountBlock Block) : Fate;

    /// <summary>R16: on a business date, one earlier transaction of the account is undone, if one can be.</summary>
    public sealed record Undone(DateOnly On) : Fate;

    /// <summary>R17: on a business date, one more deposit or withdrawal is booked, dated <paramref name="Day"/>.</summary>
    public sealed record BackDated(DateOnly On, DateOnly Day) : Fate;

    /// <summary>R15: applied for, and never approved.</summary>
    public sealed record NeverActivated : Fate;
}
