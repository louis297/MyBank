using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// The two GL accounts that the interest of a product is booked to (PE2 R8), both in its currency and with no subledger. Several products may
/// name the same two, and those of a product never change.
/// </summary>
/// <param name="Expense">The interest expense: what the bank has spent on interest.</param>
/// <param name="Payable">The interest payable: what the bank owes of it, until it is paid.</param>
public sealed record InterestGlAccounts(GlAccountNumber Expense, GlAccountNumber Payable);
