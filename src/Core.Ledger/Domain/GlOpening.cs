using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The rules of the opening posting of a GL account (MG3 R9).</summary>
public static class GlOpening
{
    /// <summary>How many lines an opening posting has.</summary>
    public const int LineCount = 2;

    /// <summary>The first reason of the chart to refuse it, or null when there is none.</summary>
    /// <param name="glAccount">The GL account that brings a balance.</param>
    /// <param name="migrationTransit">The GL account that was named as the migration transit account.</param>
    /// <param name="currency">The currency of the balance.</param>
    /// <param name="chart">The two GL accounts, as far as the chart has them, by their numbers.</param>
    public static GlOpeningRefusal? ReasonToRefuse(
        GlAccountNumber glAccount, GlAccountNumber migrationTransit, Currency currency, IReadOnlyDictionary<GlAccountNumber, GlAccountContent> chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        GlAccountNumber[] both = [glAccount, migrationTransit];
        if (both.FirstOrDefault(number => !chart.ContainsKey(number)) is { } unknown)
        {
            return new GlOpeningRefusal.UnknownGlAccount(unknown);
        }

        if (glAccount == migrationTransit)
        {
            return new GlOpeningRefusal.SameGlAccount();
        }

        if (both.FirstOrDefault(number => chart[number].HasSubledger) is { } withSubledger)
        {
            return new GlOpeningRefusal.HasSubledger(withSubledger);
        }

        return both.FirstOrDefault(number => chart[number].Currency != currency) is { } other
            ? new GlOpeningRefusal.WrongCurrency(other, chart[other].Currency)
            : null;
    }

    /// <summary>
    /// The two lines, a debit and then a credit, of the balance without its sign. One above zero is on the side that raises the GL account, and one below zero on
    /// the other. Throws for a balance of zero, which has no posting.
    /// </summary>
    /// <param name="type">The type of the GL account that brings the balance.</param>
    /// <param name="glAccount">Its number.</param>
    /// <param name="migrationTransit">The number of the migration transit account.</param>
    /// <param name="balance">The balance that it brings.</param>
    public static IReadOnlyList<PostingLine> Lines(GlAccountType type, GlAccountNumber glAccount, GlAccountNumber migrationTransit, Money balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        var zero = Money.Zero(balance.Currency);
        if (balance == zero)
        {
            throw new ArgumentException("A GL account that brings no balance has no opening posting.", nameof(balance));
        }

        var (side, amount) = balance > zero ? (type.RaisedBy(), balance) : (type.RaisedBy().Other(), -balance);
        var (debited, credited) = side == Side.Debit ? (glAccount, migrationTransit) : (migrationTransit, glAccount);
        return [PostingLine.Of(debited, Side.Debit, amount), PostingLine.Of(credited, Side.Credit, amount)];
    }
}
