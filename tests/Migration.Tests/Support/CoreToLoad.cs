using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// MG5 R36: a core that the small package can be loaded into: the first business date 2026-12-06, and the reference data that the package needs (MG2 R32), made by
/// the fixtures of Testing. A test changes the date, a GL account or a product before it makes the core.
/// </summary>
public sealed class CoreToLoad
{
    public static readonly BusinessDate LoadedOn = BusinessDate.Of(2026, 12, 6);

    /// <summary>The first business date, or null for a core that has none, and then no reference data either.</summary>
    public BusinessDate? First { get; set; } = LoadedOn;

    /// <summary>The GL accounts, by their numbers.</summary>
    public Dictionary<string, GlAccountToOpen> Chart { get; } = new[] { "NZD", "USD" }
        .SelectMany(currency => new[]
        {
            KeyValuePair.Create($"1010-{currency}", new GlAccountToOpen(GlAccountType.Asset, currency)),
            KeyValuePair.Create($"1090-{currency}", new GlAccountToOpen(GlAccountType.Asset, currency)),
            KeyValuePair.Create($"2010-{currency}", new GlAccountToOpen(GlAccountType.Liability, currency, HasSubledger: true)),
            KeyValuePair.Create($"2020-{currency}", new GlAccountToOpen(GlAccountType.Liability, currency)),
            KeyValuePair.Create($"2030-{currency}", new GlAccountToOpen(GlAccountType.Liability, currency)),
            KeyValuePair.Create($"2040-{currency}", new GlAccountToOpen(GlAccountType.Liability, currency)),
            KeyValuePair.Create($"5010-{currency}", new GlAccountToOpen(GlAccountType.Expense, currency)),
        })
        .ToDictionary();

    /// <summary>The products, by their codes.</summary>
    public Dictionary<string, ProductToOpen> Products { get; } = new()
    {
        ["SNZD-OLD"] = new ProductToOpen("NZD", (0m, 3.65m)),
        ["SUSD"] = new ProductToOpen("USD", (0m, 1.825m)),
    };

    public async Task<TestDatabase> Make()
    {
        var database = await TestRun.FreshDatabase(
            first: First is { } first ? new FirstBusinessDate(first, CalendarMode.FastForward, TimeProvider.System) : null,
            currencies: First is null ? null : [Currency.FromCode("NZD"), Currency.FromCode("USD")]);
        if (First is null)
        {
            return database;
        }

        foreach (var (number, account) in Chart)
        {
            await database.OpenGlAccount(account.Type, Currency.FromCode(account.Currency), account.HasSubledger, @as: GlAccountNumber.Of(number));
        }

        foreach (var (code, product) in Products)
        {
            var currency = Currency.FromCode(product.Currency);
            GlAccountNumber Of(string kind) => GlAccountNumber.Of($"{kind}-{product.Currency}");
            var tiers = product.Tiers.Length == 0 ? null : TiersOf(currency, product.Tiers);
            await database.OpenProduct(
                currency,
                Of("2010"),
                tiers is null ? null : new Actual365().Word,
                tiers,
                interestGlAccounts: tiers is null ? null : new InterestGlAccounts(Of("5010"), Of("2020")),
                taxPayable: tiers is null ? null : Of("2030"),
                dormancyPeriod: product.DormancyDays is { } days ? DormancyPeriod.Of(days) : null,
                @as: ProductCode.Of(code));
        }

        return database;
    }

    public static Tiers TiersOf(Currency currency, params (decimal From, decimal Rate)[] tiers) =>
        Tiers.Of(tiers.Select(tier => Tier.Of(Money.Of(tier.From, currency), AnnualRate.Of(tier.Rate))));
}

/// <summary>A GL account of a core that a test makes.</summary>
public sealed record GlAccountToOpen(GlAccountType Type, string Currency, bool HasSubledger = false);

/// <summary>A product of a core that a test makes. One with no tier pays no interest.</summary>
public sealed record ProductToOpen(string Currency, params (decimal From, decimal Rate)[] Tiers)
{
    /// <summary>Its dormancy period in days, or null for a product that sets none.</summary>
    public int? DormancyDays { get; init; }
}
