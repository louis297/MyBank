using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The lines of an account that have one value date, added up (PE6 R4 and R5).</summary>
/// <param name="ValueDate">The value date of their postings.</param>
/// <param name="Sums">The sum of the debit lines and the sum of the credit lines, of those lines alone.</param>
public sealed record ValueDateSums(BusinessDate ValueDate, AccountSums Sums);
