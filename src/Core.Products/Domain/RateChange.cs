using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>What a change of rates asks for (PE1 R12). A request that comes again under its request id has the same content when all three are the same.</summary>
/// <param name="Product">The product.</param>
/// <param name="HoldsFrom">The business date from which the new rates hold.</param>
/// <param name="Tiers">The new tiers.</param>
public sealed record RateChange(ProductCode Product, BusinessDate HoldsFrom, Tiers Tiers);
