using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;

namespace MyBank.Migration.Tests.Support;

/// <summary>A package of as many customers and accounts as a test asks for, in NZD and under one product, which agrees with itself.</summary>
internal static class LargePackage
{
    /// <param name="asAt">The day as at.</param>
    /// <param name="customers">How many customers it has, each with a tax number and a chosen rate.</param>
    /// <param name="accounts">How many accounts, each with money and with interest that it had earned. The customers share them out in their order.</param>
    /// <param name="unused">How many of them are unused since 2025-12-31.</param>
    /// <param name="withAHold">How many of them have a hold.</param>
    public static WrittenPackage Write(string asAt, int customers, int accounts, int unused, int withAHold)
    {
        var package = new WrittenPackage { AsAt = asAt };
        package.AddProduct("SNZD-OLD", "NZD", "3.65");
        foreach (var (taxNumber, place) in TaxNumbers().Take(customers).Select((number, place) => (number, place)))
        {
            package.AddCustomer(CustomerAt(place), "person", $"Customer {place + 1}", taxNumber, "17.5");
        }

        var held = 0m;
        foreach (var (number, place) in AccountNumbers().Take(accounts).Select((number, place) => (number, place)))
        {
            var balance = 1_000.37m + (place % 9_000);
            held += balance;
            package.AddAccount(
                number,
                CustomerAt(place / (accounts / customers)),
                "SNZD-OLD",
                balance.ToString(CultureInfo.InvariantCulture),
                $"{1 + (place % 30)}.23456789",
                blocks: null,
                unusedSince: place % (accounts / unused) == 1 ? "2025-12-31" : "2026-12-01",
                place % (accounts / withAHold) == 0 ? [("25", "Taken on: hold of 2026-12-03")] : [])["firstOpenedOn"] = "2025-11-01";
        }

        package.AddGlBalance("1010-NZD", "asset", "NZD", held.ToString("0.##", CultureInfo.InvariantCulture));
        var total = held.ToString("0.00", CultureInfo.InvariantCulture);
        package.Gl.AddRange([("1010-NZD", "debit", total), ("2010-NZD", "credit", total), ("2030-NZD", "credit", "0.00"), ("5010-NZD", "debit", "0.00")]);
        return package;
    }

    private static string CustomerAt(int place) => $"C{place + 1:D6}";

    /// <summary>Texts that the tax rule reads.</summary>
    private static IEnumerable<string> TaxNumbers()
    {
        var rule = new NewZealandTaxRule();
        return Enumerable.Range(49_000_000, int.MaxValue - 49_000_000).Select(number => number.ToString(CultureInfo.InvariantCulture)).Where(text => rule.Read(text) is not null);
    }

    /// <summary>Texts that the account number rule reads and that are not of its own serials, three for each base: one base in eleven has no check digit.</summary>
    private static IEnumerable<string> AccountNumbers() =>
        from number in Enumerable.Range(0, 500_000)
        where NewZealandAccountNumberRule.OfTheNewCore.Read($"99-0001-{number:D7}-000") is not null
        from suffix in Enumerable.Range(0, 3)
        select $"99-0001-{number:D7}-{suffix:D3}";
}
