using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Payments.Domain;

/// <summary>
/// What the payments module knows of a booking (CH4 R26, CH5 R22, CH6 R29). What is said of a booking never changes.
/// </summary>
/// <param name="Account">The account the booking is on.</param>
/// <param name="Direction">Whether it is a credit or a debit.</param>
/// <param name="Amount">Its amount.</param>
/// <param name="EndToEndId">The instruction id of the instruction behind it, unchanged. None for the credit of an inward payment, and for the debit of its recall.</param>
/// <param name="Counterparty">The payee of the instruction behind it, or the payer of the inward payment.</param>
/// <param name="Reference">The reference that travels with the payment, or none.</param>
/// <param name="Returns">For the credit that sends an outward payment back, the debit it returns. For the debit that sends an inward payment back, the credit it returns. Otherwise none.</param>
/// <param name="ReturnReason">Why the payment came back, or went back. There exactly when it returns a booking.</param>
public sealed record KnownBooking(
    AccountNumber Account, Direction Direction, Money Amount, string? EndToEndId, Counterparty Counterparty, string? Reference, BookingReference? Returns, ReturnReason? ReturnReason);

/// <summary>The other side of a payment: its name and its account, as they came.</summary>
public sealed record Counterparty(string Name, string Account);
