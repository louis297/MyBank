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
}
