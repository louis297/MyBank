using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Payments.Domain;

/// <summary>Whom an inward payment is from: the name and the account, as the operator gave them (CH5 R3).</summary>
public sealed record Payer(string Name, string Account);

/// <summary>
/// The content of an inward payment (CH5 R9 and R10). Two contents are the same exactly when they are equal: the account
/// number, the amount as money, the payer's name and account, and the reference, each text compared code point for code
/// point.
/// </summary>
public sealed record InwardPayment(AccountNumber Account, Money Amount, Payer Payer, string? Reference);
