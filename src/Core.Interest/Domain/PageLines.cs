using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>What one accrual books (PE2 R20).</summary>
/// <param name="GlAccounts">The GL accounts of interest of the account's product.</param>
/// <param name="Amount">The GL amount of the accrual.</param>
public sealed record AccrualToBook(InterestGlAccounts GlAccounts, Money Amount);

/// <summary>The lines of the posting of a page's accruals (PE2 R20, ADR 0009 point 16).</summary>
public static class PageLines
{
    /// <summary>
    /// For each pair of an interest expense and an interest payable, in the order of their GL account numbers, the total of its accruals: a debit of the
    /// expense and a credit of the payable. A total below zero has the sides exchanged, and one of zero has no line. With no lines there is no posting.
    /// </summary>
    public static IReadOnlyList<PostingLine> Of(IEnumerable<AccrualToBook> accruals) =>
    [
        .. accruals
            .GroupBy(its => its.GlAccounts, its => its.Amount)
            .OrderBy(pair => pair.Key.Expense.Value, StringComparer.Ordinal)
            .ThenBy(pair => pair.Key.Payable.Value, StringComparer.Ordinal)
            .SelectMany(pair => LinesOf(pair.Key, pair.Aggregate((sum, amount) => sum + amount))),
    ];

    private static IEnumerable<PostingLine> LinesOf(InterestGlAccounts pair, Money total)
    {
        var zero = Money.Zero(total.Currency);
        if (total == zero)
        {
            return [];
        }

        return total > zero
            ? [PostingLine.Of(pair.Expense, Side.Debit, total), PostingLine.Of(pair.Payable, Side.Credit, total)]
            : [PostingLine.Of(pair.Payable, Side.Debit, -total), PostingLine.Of(pair.Expense, Side.Credit, -total)];
    }
}
