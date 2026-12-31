namespace MyBank.Migration.Domain;

/// <summary>
/// The layer <c>accrued-interest</c> (MG5 R32): what each account of the package had earned against its opening accrued interest in the core, and their sum against the
/// control total. Both sides are the legacy core's own figure, read by two programs: the layer shows that it came whole, and not that it is right.
/// </summary>
internal static class AccruedInterestLayer
{
    public static Layer Of(Package package, LoadedCore core)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(core);
        var held = core.Accounts.ToDictionary(account => account.Number, account => account.OpeningAccruedInterest?.Amount.Amount);
        var differing = package.Accounts
            .Select(its => (Number: its.Account.Number, Package: its.OpeningAccruedInterest.Amount, Core: held.GetValueOrDefault(its.Account.Number)))

            // An account that brought nothing may have no record of it.
            .Where(its => its.Package != (its.Core ?? 0))
            .OrderBy(its => its.Number.Value, StringComparer.Ordinal)
            .Select(its => new DifferingRecord("account", its.Number.Value, [new DifferingWord("openingAccruedInterest", (its.Package, its.Core))]));
        return new Layer
        {
            Name = "accrued-interest",
            FirstSide = "package+control-totals",
            Compared = [new ComparedRecords("interest", package.Accounts.Count, core.Accounts.Count, [.. differing])],
            Figures =
            [
                .. package.Totals.InterestNotPosted
                    .Select(total => new Figure(
                        "interest",
                        total.Currency,
                        total.Amount,
                        [new StatedChange("CR2", -package.Cleansing["CR2"].Sum(total.Currency))],
                        core.Accounts.Where(account => account.Currency.Code == total.Currency).Sum(account => account.OpeningAccruedInterest?.Amount.Amount ?? 0)))
                    .OrderBy(figure => figure.Keys, StringComparer.Ordinal),
            ],
        };
    }
}
