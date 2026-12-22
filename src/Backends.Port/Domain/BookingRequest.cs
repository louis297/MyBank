using MyBank.Primitives;

namespace MyBank.Backends.Port.Domain;

/// <summary>
/// One debit or one credit of one account that the bank asks a backend to make (CH4 R31). It carries no date: the
/// backend books it on its own business date.
/// </summary>
public sealed record BookingRequest
{
    private BookingRequest(AccountNumber account, Direction direction, Money amount, BookingReference reference)
    {
        Account = account;
        Direction = direction;
        Amount = amount;
        Reference = reference;
    }

    public AccountNumber Account { get; }

    public Direction Direction { get; }

    public Money Amount { get; }

    public BookingReference Reference { get; }

    /// <summary>The booking to ask for. Throws when the amount is not above zero.</summary>
    public static BookingRequest Of(AccountNumber account, Direction direction, Money amount, BookingReference reference)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(reference);
        return amount > Money.Zero(amount.Currency)
            ? new BookingRequest(account, direction, amount, reference)
            : throw new ArgumentException("The amount of a booking is above zero.", nameof(amount));
    }
}
