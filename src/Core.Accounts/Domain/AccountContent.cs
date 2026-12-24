using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>What is said of an account when it is opened (CL2 R12), and what a repeat is compared by. None of the three ever changes.</summary>
/// <param name="Customer">Its customer.</param>
/// <param name="Currency">Its currency, which is that of its GL account.</param>
/// <param name="GlAccount">The GL account that it stands under.</param>
public sealed record AccountContent(CustomerNumber Customer, Currency Currency, GlAccountNumber GlAccount);
