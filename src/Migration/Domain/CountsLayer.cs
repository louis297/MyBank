using System.Security.Cryptography;
using System.Text;

namespace MyBank.Migration.Domain;

/// <summary>
/// The layer <c>counts</c> (MG5 R28): every whole number of the control totals against what the batch took on, with what the cleansing rules state between them, and
/// the numbers themselves by their SHA-256.
/// </summary>
internal static class CountsLayer
{
    public static Layer Of(Package package, LoadedCore core)
    {
        var (totals, cleansing) = (package.Totals, package.Cleansing);
        var leftOut = LeftOut(cleansing);
        return new Layer
        {
            Name = "counts",
            FirstSide = "control-totals",
            Numbers =
            [
                new NumbersHeld("customers", totals.Customers.Sha256, Sha256(core.Customers.Select(customer => customer.Number.Value).Concat(cleansing["CR8"].Named.Select(named => named.Number)))),
                new NumbersHeld("accounts", totals.Accounts.Sha256, Sha256(core.Accounts.Select(account => account.Number.Value).Concat(leftOut.Select(account => account.Number)))),
            ],
            Figures =
            [
                new Figure("customers", string.Empty, totals.Customers.Count, [new StatedChange("CR8", -cleansing["CR8"].Named.Count)], core.Customers.Count),
                new Figure(
                    "tax-numbers",
                    string.Empty,
                    totals.TaxNumbersHeld,
                    [
                        new StatedChange("CR8", -cleansing["CR8"].Named.Count(named => named.Beside[0] == "held")),
                        new StatedChange("CR10", -cleansing["CR10"].Named.Count(named => named.Beside[0] is "fails" or "text")),
                    ],
                    core.Customers.Count(customer => customer.TaxData?.TaxNumber is not null)),
                new Figure("accounts", string.Empty, totals.Accounts.Count, ByRule(leftOut), core.Accounts.Count),
                .. totals.Balances
                    .Select(total => new Figure(
                        "accounts-by-currency",
                        total.Currency,
                        total.Accounts,
                        ByRule(leftOut.Where(account => account.Currency == total.Currency)),
                        core.Accounts.Count(account => account.Currency.Code == total.Currency)))
                    .OrderBy(figure => figure.Keys, StringComparer.Ordinal),
                .. AccountsInUse(package, core).OrderBy(figure => figure.Keys, StringComparer.Ordinal),
                .. Blocks(totals, cleansing, core).OrderBy(figure => figure.Keys, StringComparer.Ordinal),
                .. totals.OnHold
                    .Select(total => new Figure(
                        "accounts-on-hold", total.Currency, total.Accounts, [], core.Accounts.Count(account => account.Currency.Code == total.Currency && account.OnHold.Amount > 0)))
                    .OrderBy(figure => figure.Keys, StringComparer.Ordinal),
            ],
        };
    }

    /// <summary>The accounts that CR1 to CR4 left out. One that two of them name is counted once, under the first of the two.</summary>
    private static IReadOnlyList<(string Rule, string Number, string Currency)> LeftOut(CleansingReport cleansing) =>
    [
        .. new (string Rule, int Currency)[] { ("CR1", 0), ("CR2", 0), ("CR3", 1), ("CR4", 0) }
            .SelectMany(its => cleansing[its.Rule].Named.Select(named => (its.Rule, named.Number, Currency: named.Beside[its.Currency])))
            .DistinctBy(account => account.Number),
    ];

    private static IReadOnlyList<StatedChange> ByRule(IEnumerable<(string Rule, string Number, string Currency)> leftOut)
    {
        var counted = leftOut.CountBy(account => account.Rule).ToDictionary();
        return [.. new[] { "CR1", "CR2", "CR3", "CR4" }.Select(rule => new StatedChange(rule, -counted.GetValueOrDefault(rule)))];
    }

    /// <summary>One figure for each product code that a control total, a line of CR5 or an account of the batch names. CR5 moves an account from the one to the other.</summary>
    private static IEnumerable<Figure> AccountsInUse(Package package, LoadedCore core)
    {
        var moved = package.Cleansing["CR5"].Named.Select(named => (From: named.Beside[2], To: named.Beside[3])).ToList();
        var inCore = core.Accounts.CountBy(account => (Product: account.Product?.Value ?? "none", Currency: account.Currency.Code)).ToDictionary();
        var inTotals = package.Totals.AccountsInUse.ToDictionary(total => (Product: total.ProductCode, total.Currency), total => total.Count);

        // A line of CR5 names no currency. The two products of one have the currency of the account, which is that of either.
        var currencies = inTotals.Keys.Concat(inCore.Keys).Concat(package.Products.Select(product => (Product: product.Code.Value, Currency: product.Currency.Code)))
            .DistinctBy(key => key.Product)
            .ToDictionary(key => key.Product, key => key.Currency);
        var ofMoved = moved.Distinct().SelectMany(its => new[] { (Product: its.From, Other: its.To), (Product: its.To, Other: its.From) })
            .Select(its => (its.Product, Currency: currencies.GetValueOrDefault(its.Product) ?? currencies.GetValueOrDefault(its.Other) ?? "none"));
        return inTotals.Keys.Concat(inCore.Keys).Concat(ofMoved).Distinct().Select(key => new Figure(
            "accounts-in-use",
            $"{key.Product} {key.Currency}",
            inTotals.GetValueOrDefault(key),
            [new StatedChange("CR5", moved.Count(its => its.To == key.Product) - moved.Count(its => its.From == key.Product))],
            inCore.GetValueOrDefault(key)));
    }

    /// <summary>The three figures of the blocks, always. The core has no account freeze that blocks credits alone: CR6 made each one a freeze of all activity.</summary>
    private static IEnumerable<Figure> Blocks(ControlTotals totals, CleansingReport cleansing, LoadedCore core)
    {
        var changed = cleansing["CR6"].Named.Count;
        return new[] { (Blocks: "allActivity", Stated: new[] { new StatedChange("CR6", changed) }), ("credits", [new StatedChange("CR6", -changed)]), ("debits", []) }
            .Select(its => new Figure(
                "blocks",
                its.Blocks,
                totals.Blocks.SingleOrDefault(total => total.Blocks == its.Blocks)?.Count ?? 0,
                its.Stated,
                core.Accounts.Count(account => account.Freeze is { } freeze && Core.Accounts.Domain.FreezeBlocksWords.Word(freeze.Blocks) == its.Blocks)));
    }

    /// <summary>The SHA-256 of numbers as the control report takes it: each once and followed by a line feed, in ordinal order (LG5 R18).</summary>
    private static string Sha256(IEnumerable<string> numbers) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(numbers.Distinct().Order(StringComparer.Ordinal).Select(number => $"{number}\n")))));
}
