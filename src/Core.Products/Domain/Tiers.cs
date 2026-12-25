using System.Diagnostics.CodeAnalysis;
using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>What of a balance lies in a tier, with the tier's annual rate (PE1 R10).</summary>
/// <param name="Part">The part of the balance. Never below zero.</param>
/// <param name="Rate">The rate that the part earns.</param>
public sealed record TierPart(Money Part, AnnualRate Rate);

/// <summary>
/// The tiers of a rate set (PE1 R10): 1 to 10 of them, in one currency, the first from zero and each later one from an amount above that
/// of the one before it. Two are the same when they have the same amounts and the same rates, place for place.
/// </summary>
public sealed class Tiers : IEquatable<Tiers>
{
    private const int Most = 10;

    private Tiers(IReadOnlyList<Tier> inOrder) => InOrder = inOrder;

    /// <summary>The tiers, the one at the place 1 first.</summary>
    public IReadOnlyList<Tier> InOrder { get; }

    /// <summary>The currency of every amount of them.</summary>
    public Currency Currency => InOrder[0].From.Currency;

    /// <summary>The tiers in this order, or false when they are none.</summary>
    public static bool TryOf(IEnumerable<Tier> tiers, [NotNullWhen(true)] out Tiers? made) => throw new NotImplementedException();

    /// <summary>The tiers in this order. Throws when they are none.</summary>
    public static Tiers Of(params IEnumerable<Tier> tiers) =>
        TryOf(tiers, out var made)
            ? made
            : throw new ArgumentException($"Tiers are 1 to {Most}, in one currency, the first from zero and each other from above the one before.", nameof(tiers));

    /// <summary>
    /// For each tier in order, the part of the balance that lies in it: money at the edge of a tier is in the tier below it, and the last
    /// tier has no end. All are zero for a balance of zero or below; the parts of any other add up to it. A balance in another currency is a
    /// mistake of the caller, and throws.
    /// </summary>
    public IReadOnlyList<TierPart> PartsOf(Money balance) => throw new NotImplementedException();

    public bool Equals(Tiers? other) => throw new NotImplementedException();

    public override bool Equals(object? obj) => Equals(obj as Tiers);

    public override int GetHashCode() => InOrder.Aggregate(0, HashCode.Combine);

    private static Money PartIn(Tier tier, Money? end, Money balance)
    {
        if (balance <= tier.From)
        {
            return Money.Zero(balance.Currency);
        }

        return (end is not null && balance > end ? end : balance) - tier.From;
    }
}
