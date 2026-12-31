using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The rules of the opening posting of a GL account (MG3 R9).</summary>
public static class GlOpening
{
    /// <summary>The first reason of the chart to refuse it, or null when there is none.</summary>
    /// <param name="glAccount">The GL account that brings a balance.</param>
    /// <param name="migrationTransit">The GL account that was named as the migration transit account.</param>
    /// <param name="currency">The currency of the balance.</param>
    /// <param name="chart">The two GL accounts, as far as the chart has them, by their numbers.</param>
    public static GlOpeningRefusal? ReasonToRefuse(
        GlAccountNumber glAccount, GlAccountNumber migrationTransit, Currency currency, IReadOnlyDictionary<GlAccountNumber, GlAccountContent> chart) =>
        throw new NotImplementedException();

    /// <summary>
    /// The two lines, a debit and then a credit, of the balance without its sign. One above zero is on the side that raises the GL account, and one below zero on
    /// the other. Throws for a balance of zero, which has no posting.
    /// </summary>
    /// <param name="type">The type of the GL account that brings the balance.</param>
    /// <param name="glAccount">Its number.</param>
    /// <param name="migrationTransit">The number of the migration transit account.</param>
    /// <param name="balance">The balance that it brings.</param>
    public static IReadOnlyList<PostingLine> Lines(GlAccountType type, GlAccountNumber glAccount, GlAccountNumber migrationTransit, Money balance) =>
        throw new NotImplementedException();
}
