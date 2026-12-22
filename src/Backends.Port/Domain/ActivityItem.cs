using MyBank.Primitives;

namespace MyBank.Backends.Port.Domain;

/// <summary>One item of an account's activity (CH2 R19): a movement, an undoing, or an unreadable item.</summary>
public abstract record ActivityItem
{
    private protected ActivityItem()
    {
    }

    /// <summary>The item's source reference, when it has one. Only an unreadable item may have none.</summary>
    public abstract SourceReference? Source { get; }
}

/// <summary>
/// Money that came into the account or left it (CH2 R20): an amount above zero, the booking date and the value date
/// as the backend recorded them, its kind, and the booking reference of the booking that made it, or none (CH4 R34).
/// </summary>
public sealed record Movement : ActivityItem
{
    private Movement(
        SourceReference source,
        Direction direction,
        Money amount,
        BusinessDate bookingDate,
        BusinessDate valueDate,
        MovementKind kind,
        BookingReference? bookingReference)
    {
        Source = source;
        Direction = direction;
        Amount = amount;
        BookingDate = bookingDate;
        ValueDate = valueDate;
        Kind = kind;
        BookingReference = bookingReference;
    }

    public override SourceReference Source { get; }

    public Direction Direction { get; }

    public Money Amount { get; }

    public BusinessDate BookingDate { get; }

    public BusinessDate ValueDate { get; }

    public MovementKind Kind { get; }

    /// <summary>The reference of the booking that the bank asked for and that made this movement, or none.</summary>
    public BookingReference? BookingReference { get; }

    /// <summary>The movement. Throws when the amount is not above zero.</summary>
    public static Movement Of(
        SourceReference source,
        Direction direction,
        Money amount,
        BusinessDate bookingDate,
        BusinessDate valueDate,
        MovementKind kind,
        BookingReference? bookingReference = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(amount);
        return amount > Money.Zero(amount.Currency)
            ? new Movement(source, direction, amount, bookingDate, valueDate, kind, bookingReference)
            : throw new ArgumentException("The amount of a movement is above zero.", nameof(amount));
    }
}

/// <summary>
/// The taking back of one earlier movement, which it names by its source reference (CH2 R21). It carries no amount and
/// no direction: they are the movement's, turned round.
/// </summary>
public sealed record Undoing : ActivityItem
{
    private Undoing(SourceReference source, SourceReference undoes, BusinessDate bookingDate, BusinessDate valueDate)
    {
        Source = source;
        Undoes = undoes;
        BookingDate = bookingDate;
        ValueDate = valueDate;
    }

    public override SourceReference Source { get; }

    /// <summary>The source reference of the movement it undoes.</summary>
    public SourceReference Undoes { get; }

    public BusinessDate BookingDate { get; }

    public BusinessDate ValueDate { get; }

    /// <summary>The undoing. Throws when its own source reference is the one it undoes.</summary>
    public static Undoing Of(SourceReference source, SourceReference undoes, BusinessDate bookingDate, BusinessDate valueDate)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(undoes);
        return source != undoes
            ? new Undoing(source, undoes, bookingDate, valueDate)
            : throw new ArgumentException("An undoing does not undo itself.", nameof(undoes));
    }
}

/// <summary>
/// Where the backend has activity that the adapter cannot give as a movement or an undoing (CH2 R22). It carries the
/// reason, as text for a log entry, and the source reference when the adapter could make one.
/// </summary>
public sealed record UnreadableItem : ActivityItem
{
    public UnreadableItem(string reason, SourceReference? source)
    {
        Reason = reason;
        Source = source;
    }

    public string Reason { get; }

    public override SourceReference? Source { get; }
}
