using System.Diagnostics.CodeAnalysis;
using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>A tier of a rate set (PE1 R10): the balance from which it begins, which is not below zero, and the annual rate of what lies in it.</summary>
public sealed record Tier
{
    private Tier(Money from, AnnualRate rate) => (From, Rate) = (from, rate);

    /// <summary>The balance from which the tier begins.</summary>
    public Money From { get; }

    public AnnualRate Rate { get; }

    /// <summary>The tier, or false when the amount is below zero.</summary>
    public static bool TryOf(Money from, AnnualRate rate, [NotNullWhen(true)] out Tier? tier)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(rate);
        tier = from >= Money.Zero(from.Currency) ? new Tier(from, rate) : null;
        return tier is not null;
    }

    /// <summary>The tier. Throws when the amount is below zero.</summary>
    public static Tier Of(Money from, AnnualRate rate) =>
        TryOf(from, rate, out var tier) ? tier : throw new ArgumentException("A tier begins at a balance that is not below zero.", nameof(from));
}
