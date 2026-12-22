using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Payments.Domain;

/// <summary>To whom a payment goes: the name and the account, as they came (CH4 R3, R11).</summary>
public sealed record Payee(string Name, string Account);

/// <summary>
/// A payment instruction as the payments module is given it (CH4 R13): whose it is, under which instruction id, and its
/// content. Two instructions of one corporate customer with one instruction id have the same content exactly when they
/// are equal: the account number, the amount as money, the payee's name and account, and the reference, each text
/// compared code point for code point (R18).
/// </summary>
public sealed record PaymentInstruction(
    string CorporateCustomerId, string InstructionId, AccountNumber Account, Money Amount, Payee Payee, string? Reference);
