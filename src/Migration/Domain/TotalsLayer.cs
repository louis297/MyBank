namespace MyBank.Migration.Domain;

/// <summary>The layer <c>totals</c> (MG5 R29): the money of the accounts, and what is on hold, for each currency.</summary>
internal static class TotalsLayer
{
    public static Layer Of(Package package, LoadedCore core)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(core);
        return new Layer
        {
            Name = "totals",
            FirstSide = "control-totals",
            Figures =
            [
                .. package.Totals.Balances
                    .Select(total => new Figure(
                        "balances",
                        total.Currency,
                        total.Amount,
                        [new StatedChange("CR3", -package.Cleansing["CR3"].Sum(total.Currency)), new StatedChange("CR7", package.Cleansing["CR7"].Sum(total.Currency))],
                        Sum(core, total.Currency, account => account.Balance.Amount)))
                    .OrderBy(figure => figure.Keys, StringComparer.Ordinal),

                // No rule changes a hold.
                .. package.Totals.OnHold
                    .Select(total => new Figure("on-hold", total.Currency, total.Amount, [], Sum(core, total.Currency, account => account.OnHold.Amount)))
                    .OrderBy(figure => figure.Keys, StringComparer.Ordinal),
            ],
        };
    }

    private static decimal Sum(LoadedCore core, string currency, Func<CoreAccount, decimal> amount) => core.Accounts.Where(account => account.Currency.Code == currency).Sum(amount);
}
