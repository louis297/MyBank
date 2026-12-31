using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>The GL account that the caller of a taking on names as the other side of the balances in a currency (MG3 R7).</summary>
/// <param name="Currency">The currency.</param>
/// <param name="GlAccount">The GL account.</param>
public sealed record MigrationTransitAccount(Currency Currency, GlAccountNumber GlAccount);
