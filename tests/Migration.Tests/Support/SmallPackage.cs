namespace MyBank.Migration.Tests.Support;

/// <summary>
/// MG5 R36: the small package, which agrees with itself. It is as at 2026-12-05, and has six customers and ten accounts under two products in two currencies, with
/// holds, both kinds of account freeze, a balance of zero, two amounts of interest that round down, and the balances of GL accounts that bring both migration
/// transit accounts to zero. Each cleansing rule that changes a figure names a record.
/// </summary>
/// <remarks>In pages of three, each page of accounts brings interest that rounds to more than zero.</remarks>
public static class SmallPackage
{
    public const string Person = "C000001";
    public const string Spelled = "C000002";
    public const string Accented = "C000003";
    public const string Company = "C000004";
    public const string Exempt = "C000005";
    public const string WithoutTaxData = "C000006";

    /// <summary>Two customers that were left out with their accounts: of the first the legacy bank held a tax number.</summary>
    public const string LeftOutHeld = "C000007";
    public const string LeftOutNone = "C000008";

    /// <summary>801.69, 1.23456789 earned, and two holds: 25 and then 10.50.</summary>
    public const string Used = "99-0001-0000037-000";

    /// <summary>500 in USD.</summary>
    public const string Dollars = "99-0001-0000037-001";

    /// <summary>250, with 0.004 earned, which rounds to nothing.</summary>
    public const string RoundsDown = "99-0001-0000045-000";

    /// <summary>In USD, with nothing on it and nothing earned.</summary>
    public const string Empty = "99-0001-0000045-001";

    /// <summary>1000, with 13.156 earned, frozen for debits.</summary>
    public const string FrozenForDebits = "99-0001-0000053-000";

    /// <summary>75.25 in USD, with 0.005 earned. It was blocked for credits alone, and is frozen for all activity.</summary>
    public const string FrozenForCredits = "99-0001-0000053-001";

    /// <summary>120000.50, with 300.014 earned and a hold of 99.</summary>
    public const string OfACompany = "99-0001-0000061-000";

    /// <summary>30000 in USD, with nothing earned, frozen for all activity.</summary>
    public const string Frozen = "99-0001-0000061-001";

    /// <summary>42.42, with 0.30 earned.</summary>
    public const string OfTheExempt = "99-0001-0000061-002";

    /// <summary>10 in USD, with 0.02 earned and a hold of 1.25.</summary>
    public const string Last = "99-0001-0000061-003";

    /// <param name="asAt">The day as at. The records are the same whatever it is.</param>
    public static WrittenPackage Write(string asAt = "2026-12-05")
    {
        var small = new WrittenPackage { AsAt = asAt };
        small.AddProduct("SNZD-OLD", "NZD", "3.65");
        small.AddProduct("SUSD", "USD", "1.825");

        small.AddCustomer(Person, "person", "David White", "49091850", "17.5");
        small.AddCustomer(Spelled, "person", "Mary Brown", "35901981");
        small.AddCustomer(Accented, "person", "Zoë O'Neil", "49098576", "33");
        small.AddCustomer(Company, "organisation", "Demo Corporate 1 Limited", "136410132", "28");
        small.AddCustomer(Exempt, "organisation", "Demo Trust", "81492026", exempt: true);
        small.AddCustomer(WithoutTaxData, "person", "John Smith");

        small.AddAccount(Used, Person, "SNZD-OLD", "801.69", "1.23456789", null, "2026-11-10", ("25", "Taken on: hold of 2026-12-03"), ("10.5", "Taken on: hold of 2026-12-04"));
        small.AddAccount(Dollars, Person, "SUSD", "500", "0.12345678", unusedSince: "2026-11-03");
        small.AddAccount(RoundsDown, Spelled, "SNZD-OLD", "250", "0.004", unusedSince: "2026-11-04");
        small.AddAccount(Empty, Spelled, "SUSD", "0", unusedSince: "2026-11-01");
        small.AddAccount(FrozenForDebits, Accented, "SNZD-OLD", "1000", "13.156", "debits");
        small.AddAccount(FrozenForCredits, Accented, "SUSD", "75.25", "0.005", "allActivity");
        small.AddAccount(OfACompany, Company, "SNZD-OLD", "120000.5", "300.014", null, "2026-12-05", ("99", "Taken on: hold of 2026-12-05"));
        small.AddAccount(Frozen, Company, "SUSD", "30000", blocks: "allActivity");
        small.AddAccount(OfTheExempt, Exempt, "SNZD-OLD", "42.42", "0.3");
        small.AddAccount(Last, WithoutTaxData, "SUSD", "10", "0.02", null, "2026-12-01", ("1.25", "Taken on: hold of 2026-12-02"));

        small.Named[1].AddRange(["99-0001-0000061-004 NZD", "99-0001-0000061-005 USD"]);
        small.Named[2].Add("99-0001-0000061-006 NZD 1.53 2026-11-26");
        small.Named[3].Add($"99-0001-0000061-007 {LeftOutHeld} NZD 0.87");
        small.Named[4].Add("99-0001-0000061-008 NZD");
        small.Named[5].AddRange(new[] { Used, RoundsDown, FrozenForDebits, OfACompany, OfTheExempt }.Select(account => $"{account} 3.65 4.38 SNZD SNZD-OLD"));
        small.Named[6].Add(FrozenForCredits);
        small.Named[7].AddRange([$"{Used} NZD 801.7 801.69 -0.01", $"{Dollars} USD 499.995 500 0.005"]);
        small.Named[8].AddRange([$"{LeftOutHeld} held", $"{LeftOutNone} none"]);
        small.Named[9].Add(Spelled);
        small.Named[10].Add($"{WithoutTaxData} text");

        small.AddGlBalance("1010-NZD", "asset", "NZD", "122093.29");
        small.AddGlBalance("2030-NZD", "liability", "NZD", "0.47");
        small.AddGlBalance("2040-NZD", "liability", "NZD", "0.87");
        small.AddGlBalance("5010-NZD", "expense", "NZD", "2.66");
        small.AddGlBalance("1010-USD", "asset", "USD", "30585");
        small.AddGlBalance("5010-USD", "expense", "USD", "0.25");
        small.Gl.AddRange(
        [
            ("1010-NZD", "debit", "122093.29"), ("2010-NZD", "credit", "122095.48"), ("2030-NZD", "credit", "0.47"), ("5010-NZD", "debit", "2.66"),
            ("1010-USD", "debit", "30585.00"), ("2010-USD", "credit", "30585.25"), ("2030-USD", "credit", "0.00"), ("5010-USD", "debit", "0.25"),
        ]);
        return small;
    }
}
