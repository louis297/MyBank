using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Loading;

/// <summary>
/// MG5 R14: what a core has to have before a package is loaded into it: the business date, the products and the chart. It writes nothing, and gathers every lack
/// before any is said: one line for each, with what is lacking and what was found.
/// </summary>
internal sealed class WhatALoadNeeds(BusinessDateReading dates, ChartReading chart, ProductReading products, RatesReading rates)
{
    /// <summary>What the core lacks for the package, or nothing.</summary>
    public async Task<IReadOnlyList<string>> Lacks(Package package, IReadOnlyDictionary<Currency, GlAccountNumber> transitAccounts, CancellationToken cancellationToken)
    {
        var glAccounts = (await chart.Read(cancellationToken)).GlAccounts.ToDictionary(account => account.Number, account => account.Content);
        var known = (await products.Read(cancellationToken)).ToDictionary(product => product.Code);
        var picture = await dates.Picture(cancellationToken);
        var businessDate = picture.Current?.Date ?? package.LoadedOn;
        var lacks = new List<string>(OfTheBusinessDate(package, picture));
        foreach (var product in package.Products)
        {
            lacks.AddRange(known.TryGetValue(product.Code, out var its)
                ? OfAProduct(package, product, its, businessDate, product.Rate is null ? null : await rates.Read(product.Code, businessDate, cancellationToken))
                : [$"product {product.Code}: the core has none with this code."]);
        }

        return [.. lacks, .. package.GlBalances.SelectMany(balance => OfAGlAccount(balance, glAccounts)), .. CurrenciesOf(package).SelectMany(currency => OfATransitAccount(package, currency, transitAccounts, glAccounts))];
    }

    /// <summary>The currencies in which the package brings money, against the migration transit account of each: a balance of an account above zero, or one of a GL account.</summary>
    public static IReadOnlyList<Currency> CurrenciesOf(Package package) =>
    [
        .. package.Accounts.Select(account => account.Account.Balance).Where(balance => balance > Money.Zero(balance.Currency))
            .Concat(package.GlBalances.Select(balance => balance.Balance))
            .Select(balance => balance.Currency)
            .Distinct()
            .OrderBy(currency => currency.Code, StringComparer.Ordinal),
    ];

    private static IEnumerable<string> OfTheBusinessDate(Package package, BusinessDatePicture picture)
    {
        var needed = $"The package is as at {package.AsAt}, so it is loaded on {package.LoadedOn}";
        if (picture.Current is not { } current)
        {
            yield return $"business-date: the core has none. {needed}: an operator sets it, before the reference data is made.";
        }
        else if (current.Date != package.LoadedOn)
        {
            var closing = current.State == BusinessDateState.Closing ? ", which is closing" : string.Empty;
            yield return $"business-date: that of the core is {current.Date}{closing}. {needed}: notTheDayBefore.";
        }
        else if (!picture.IsTakingBusiness)
        {
            yield return $"business-date: {current.Date} is closing or due, and the core is taking no business. {needed}.";
        }
    }

    private static IEnumerable<string> OfAProduct(Package package, PackageProduct needed, Product found, BusinessDate businessDate, ReadRatesOutcome? pays)
    {
        if (found.Currency != needed.Currency)
        {
            yield return $"product {needed.Code}: the core has it in {found.Currency.Code}, and the package in {needed.Currency.Code}.";
            yield break;
        }

        // Whichever of the two asks for interest, a product that pays none is one lack.
        var bringsInterest = package.Accounts.Any(account => account.Account.Product == needed.Code && account.OpeningAccruedInterest > UnroundedAmount.Zero(needed.Currency));
        if ((needed.Rate is not null || bringsInterest) && found.InterestGlAccounts is null)
        {
            yield return $"product {needed.Code}: in the core it pays no interest, or names no GL accounts of interest, and the package has a rate or an opening accrued interest for it.";
            yield break;
        }

        var tiers = (pays as ReadRatesOutcome.Found)?.Rates.Interest?.Tiers.InOrder;
        if (needed.Rate is { } rate && (tiers is not [var only] || only.Rate != rate))
        {
            yield return $"product {needed.Code}: on {businessDate} the core does not pay {rate} on the whole of a balance, as the package needs.";
        }
    }

    private static IEnumerable<string> OfAGlAccount(PackageGlBalance balance, Dictionary<GlAccountNumber, GlAccountContent> chart)
    {
        if (!chart.TryGetValue(balance.GlAccount, out var found))
        {
            yield return $"gl-account {balance.GlAccount}: the chart has none with this number.";
            yield break;
        }

        if (found.Type != balance.Type)
        {
            yield return $"gl-account {balance.GlAccount}: in the chart its type is {found.Type}, and in the package {balance.Type}.";
        }

        if (found.Currency != balance.Balance.Currency)
        {
            yield return $"gl-account {balance.GlAccount}: in the chart it is in {found.Currency.Code}, and in the package in {balance.Balance.Currency.Code}.";
        }

        if (found.HasSubledger)
        {
            yield return $"gl-account {balance.GlAccount}: accounts stand under it, so it brings no balance of its own.";
        }
    }

    private static IEnumerable<string> OfATransitAccount(
        Package package, Currency currency, IReadOnlyDictionary<Currency, GlAccountNumber> transitAccounts, Dictionary<GlAccountNumber, GlAccountContent> chart)
    {
        if (!transitAccounts.TryGetValue(currency, out var transit))
        {
            yield return $"currency {currency.Code}: the package brings money in it, and no variable {MigrationSettings.TransitAccountsPrefix}{currency.Code} names its migration transit account.";
            yield break;
        }

        if (package.GlBalances.Any(balance => balance.GlAccount == transit))
        {
            yield return $"gl-account {transit}: it is the migration transit account of {currency.Code}, and the package brings a balance for it.";
        }

        if (!chart.TryGetValue(transit, out var found))
        {
            yield return $"gl-account {transit}: the chart has none with this number, and it is to be the migration transit account of {currency.Code}.";
            yield break;
        }

        if (found.Currency != currency)
        {
            yield return $"gl-account {transit}: in the chart it is in {found.Currency.Code}, and it is to be the migration transit account of {currency.Code}.";
        }

        if (found.HasSubledger)
        {
            yield return $"gl-account {transit}: accounts stand under it, and it is to be the migration transit account of {currency.Code}.";
        }
    }
}
