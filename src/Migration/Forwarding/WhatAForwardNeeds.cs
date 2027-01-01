using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Forwarding;

/// <summary>
/// MG8 R16: what a core has to hold before a parallel run goes on in it: the package, whole; a business date of the run, or the day after it; and a settlement account
/// for each currency. It writes nothing, and gathers every lack before any is said.
/// </summary>
internal sealed class WhatAForwardNeeds(BatchReading batches, BusinessDateReading dates, ChartReading chart)
{
    /// <summary>What the core lacks for the run, or nothing.</summary>
    public async Task<IReadOnlyList<string>> Lacks(
        Package package, DatesOfARun run, IReadOnlyDictionary<Currency, GlAccountNumber> settlementAccounts, CancellationToken cancellationToken)
    {
        if (BatchOfAPackage.WhyNot(package, await batches.Read(package.Batch, cancellationToken)) is { } why)
        {
            return [why];
        }

        var lacks = new List<string>();
        var date = (await dates.Picture(cancellationToken)).Current?.Date;
        if (date is null || date < run.First || date > run.Last.AddDays(1))
        {
            lacks.Add($"business-date: that of the core is {date}. The dates of this run are {run.First} to {run.Last}.");
        }

        var glAccounts = (await chart.Read(cancellationToken)).GlAccounts.ToDictionary(account => account.Number, account => account.Content);
        lacks.AddRange(package.Accounts
            .Select(account => account.Account.Balance.Currency)
            .Distinct()
            .OrderBy(currency => currency.Code, StringComparer.Ordinal)
            .Select(currency => OfASettlementAccount(currency, settlementAccounts.GetValueOrDefault(currency), glAccounts))
            .OfType<string>());
        return lacks;
    }

    private static string? OfASettlementAccount(Currency currency, GlAccountNumber? settlement, Dictionary<GlAccountNumber, GlAccountContent> chart)
    {
        if (settlement is null)
        {
            return $"currency {currency.Code}: the package has accounts in it, and no variable {MigrationSettings.SettlementAccountsPrefix}{currency.Code} names its settlement account.";
        }

        return !chart.TryGetValue(settlement, out var found) ? $"gl-account {settlement}: the chart has none with this number, and it is to be the settlement account of {currency.Code}."
            : found.Currency != currency ? $"gl-account {settlement}: in the chart it is in {found.Currency.Code}, and it is to be the settlement account of {currency.Code}."
            : found.HasSubledger ? $"gl-account {settlement}: accounts stand under it, and it is to be the settlement account of {currency.Code}."
            : null;
    }
}
