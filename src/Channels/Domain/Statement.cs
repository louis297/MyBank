using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>
/// A balance as ISO 20022 writes it (CH8 R5): an amount with no sign, and credit or debit beside it. A balance of zero is
/// credit.
/// </summary>
public sealed record IndicatedBalance(Money Amount, Direction Direction)
{
    public static IndicatedBalance Of(Money balance) =>
        balance < Money.Zero(balance.Currency) ? new(-balance, Direction.Debit) : new(balance, Direction.Credit);
}

/// <summary>An entry of a statement (CH8 R6): what the feed gives of it, and what it was made from.</summary>
public sealed record StatedEntry(ServedEntry Served, EntryOrigin MadeFrom);

/// <summary>
/// The statement of one account for one business date that has ended (CH8 R4): the account, the statement day, and the
/// entries that lie in it, in the order of the feed.
/// </summary>
public sealed record Statement
{
    private Statement(AccountNumber account, StatementDay day, IReadOnlyList<StatedEntry> entries)
    {
        Account = account;
        Day = day;
        Entries = entries;
    }

    public AccountNumber Account { get; }

    public StatementDay Day { get; }

    public IReadOnlyList<StatedEntry> Entries { get; }

    /// <summary>The currency of the account, of both balances and of every entry.</summary>
    public Currency Currency => Day.OpeningBalance.Currency;

    /// <summary>
    /// The statement of the day. Throws unless the entries are exactly those between the day's two sequence numbers, in
    /// order: a statement that lacks an entry is never made.
    /// </summary>
    public static Statement Of(AccountNumber account, StatementDay day, IReadOnlyList<StatedEntry> entries)
    {
        var count = day.LastSequenceNumber - day.AfterSequenceNumber;
        if (entries.Count != count || entries.Where((entry, index) => entry.Served.SequenceNumber != day.AfterSequenceNumber + index + 1).Any())
        {
            throw new ArgumentException(
                $"The statement {day.StatementId} has the entries {day.AfterSequenceNumber + 1} to {day.LastSequenceNumber}, and was given {entries.Count} that are not those.",
                nameof(entries));
        }

        return new Statement(account, day, [.. entries]);
    }
}
