namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG2 R1 to R10: the reference data, and what its tables keep.</summary>
public sealed class ReferenceDataTests
{
    private static readonly string[] Currencies = ["NZD", "USD"];

    /// <summary>R3's table, once for each currency.</summary>
    private static readonly (string Code, string Name, GlAccountType Type)[] Chart =
    [
        ("1010", "Settlement", GlAccountType.Asset),
        ("1900", "Not used, asset", GlAccountType.Asset),
        ("2010", "Customer deposits", GlAccountType.Liability),
        ("2030", "Withholding tax payable", GlAccountType.Liability),
        ("2900", "Not used, liability", GlAccountType.Liability),
        ("4900", "Not used, income", GlAccountType.Income),
        ("5010", "Interest expense", GlAccountType.Expense),
        ("5900", "Not used, expense", GlAccountType.Expense),
    ];

    /// <summary>The type of GL account Fineract asks for each mapping, and whether the legacy bank uses it (R5, R9).</summary>
    private static readonly Dictionary<string, (GlAccountType Type, bool Used)> MappingTypes = new()
    {
        ["savingsReferenceAccountId"] = (GlAccountType.Asset, true),
        ["savingsControlAccountId"] = (GlAccountType.Liability, true),
        ["interestOnSavingsAccountId"] = (GlAccountType.Expense, true),
        ["overdraftPortfolioControlId"] = (GlAccountType.Asset, false),
        ["transfersInSuspenseAccountId"] = (GlAccountType.Liability, false),
        ["incomeFromFeeAccountId"] = (GlAccountType.Income, false),
        ["incomeFromPenaltyAccountId"] = (GlAccountType.Income, false),
        ["incomeFromInterestId"] = (GlAccountType.Income, false),
        ["writeOffAccountId"] = (GlAccountType.Expense, false),
    };

    [Test]
    public void There_are_two_currencies_NZD_and_USD_each_with_two_decimal_places()
    {
        Assert.That(CurrencyTable.All, Is.EqualTo(new[] { new Currency("NZD", 2), new Currency("USD", 2) }));
        Assert.That(CurrencyTable.Find("NZD"), Is.EqualTo(new Currency("NZD", 2)));
        Assert.That(CurrencyTable.Find("EUR"), Is.Null);
    }

    [Test]
    public void There_are_sixteen_GL_accounts_with_the_codes_names_and_types_of_the_chart_NZD_first()
    {
        var expected =
            from currency in Currencies
            from row in Chart
            select new GlAccount($"{row.Code}-{currency}", $"{row.Name} ({currency})", row.Type, currency);

        Assert.That(ReferenceData.GlAccounts, Is.EqualTo(expected.ToArray()));
        Assert.That(ReferenceData.GlAccounts.Select(account => account.Code), Is.Unique);
        Assert.That(ReferenceData.GlAccounts.Select(account => account.Name), Is.Unique);
    }

    [Test]
    public void Every_product_has_the_decimal_places_of_its_currency_in_the_table()
    {
        Assert.That(ReferenceData.Products, Is.Not.Empty);
        foreach (var product in ReferenceData.Products)
        {
            Assert.That(product.DecimalPlaces, Is.EqualTo(CurrencyTable.Find(product.Currency)!.DecimalPlaces), product.ShortName);
        }
    }

    [Test]
    public void There_are_four_products_with_the_short_names_names_currencies_and_rates_of_R7()
    {
        var products = ReferenceData.Products.Select(product =>
            (product.ShortName, product.Name, product.Currency, product.NominalAnnualInterestRate));

        Assert.That(products, Is.EqualTo(new[]
        {
            ("SNZD", "Savings account (NZD)", "NZD", 3.65m),
            ("SUSD", "Savings account (USD)", "USD", 1.825m),
            ("CNZD", "Corporate account (NZD)", "NZD", 0m),
            ("CUSD", "Corporate account (USD)", "USD", 0m),
        }));
        Assert.That(ReferenceData.Products.Select(product => product.ShortName.Length), Has.All.LessThanOrEqualTo(4));
        Assert.That(ReferenceData.Products.Select(product => product.ShortName), Is.Unique);
        Assert.That(ReferenceData.Products.Select(product => product.Name), Is.Unique);
    }

    [Test]
    public void Each_of_the_nine_mappings_names_an_account_of_the_chart_of_its_currency_and_type()
    {
        Assert.That(ReferenceData.Mappings.Select(mapping => mapping.RequestField), Is.EqualTo(MappingTypes.Keys));
        foreach (var product in ReferenceData.Products)
        {
            Assert.That(product.Mappings.Select(mapping => mapping.Mapping), Is.EqualTo(ReferenceData.Mappings), product.ShortName);
            foreach (var (mapping, code) in product.Mappings)
            {
                var what = $"{product.ShortName} {mapping.RequestField}";
                var account = ReferenceData.GlAccounts.SingleOrDefault(account => account.Code == code);
                Assert.That(account, Is.Not.Null, what);
                Assert.That(account!.Currency, Is.EqualTo(product.Currency), what);
                var (type, used) = MappingTypes[mapping.RequestField];
                Assert.That(account.Type, Is.EqualTo(type), what);
                Assert.That(account.Name.StartsWith("Not used", StringComparison.Ordinal), Is.EqualTo(!used), what);
            }
        }
    }

    [Test]
    public void Each_savings_product_names_the_tax_group_of_its_currency_and_each_corporate_product_none_and_rate_0()
    {
        var groups = ReferenceData.TaxGroups.ToDictionary(group => group.Name);
        var savings = ReferenceData.Products.Where(product => product.ShortName.StartsWith('S')).ToArray();
        var corporate = ReferenceData.Products.Where(product => product.ShortName.StartsWith('C')).ToArray();

        Assert.That(savings, Has.Length.EqualTo(2));
        Assert.That(corporate, Has.Length.EqualTo(2));
        foreach (var product in savings)
        {
            Assert.That(product.TaxGroup, Is.EqualTo($"Withholding tax ({product.Currency})"));
            Assert.That(groups[product.TaxGroup!].Currency, Is.EqualTo(product.Currency));
            Assert.That(product.NominalAnnualInterestRate, Is.GreaterThan(0m));
        }

        foreach (var product in corporate)
        {
            Assert.That(product.TaxGroup, Is.Null, product.ShortName);
            Assert.That(product.NominalAnnualInterestRate, Is.EqualTo(0m), product.ShortName);
        }
    }

    [Test]
    public void Each_tax_component_is_credited_to_the_withholding_tax_account_of_its_currency()
    {
        Assert.That(ReferenceData.TaxComponents, Is.EqualTo(Currencies.Select(currency =>
            new TaxComponent($"Withholding tax 17.5% ({currency})", 17.5m, $"2030-{currency}", currency, new DateOnly(2009, 1, 1)))));
        foreach (var component in ReferenceData.TaxComponents)
        {
            var account = ReferenceData.GlAccounts.Single(account => account.Code == component.CreditAccount);
            Assert.That(account.Currency, Is.EqualTo(component.Currency));
            Assert.That(account.Type, Is.EqualTo(GlAccountType.Liability));
        }
    }

    [Test]
    public void Each_tax_group_holds_the_component_of_its_currency_alone()
    {
        Assert.That(ReferenceData.TaxGroups, Is.EqualTo(Currencies.Select(currency =>
            new TaxGroup($"Withholding tax ({currency})", $"Withholding tax 17.5% ({currency})", currency, new DateOnly(2009, 1, 1)))));
        foreach (var group in ReferenceData.TaxGroups)
        {
            Assert.That(ReferenceData.TaxComponents.Single(component => component.Name == group.Component).Currency, Is.EqualTo(group.Currency));
        }
    }

    [Test]
    public void Enable_business_date_is_the_only_setting_set_and_the_seven_things_of_R10_are_the_ones_checked()
    {
        Assert.That(ReferenceData.SettingsSwitchedOn, Is.EqualTo(new[] { "enable-business-date" }));
        Assert.That(ReferenceData.CheckedSettings, Is.EqualTo(new[]
        {
            new CheckedSetting("maker-checker", false, null),
            new CheckedSetting("rounding-mode", true, 6),
            new CheckedSetting("savings-interest-posting-current-period-end", false, null),
            new CheckedSetting("allow-backdated-transaction-before-interest-posting", true, null),
            new CheckedSetting("enable-auto-generated-external-id", false, null),
        }));
        Assert.That(ReferenceData.WorkingDays, Is.EqualTo("FREQ=WEEKLY;INTERVAL=1;BYDAY=MO,TU,WE,TH,FR,SA,SU"));
        Assert.That(ReferenceData.OfficeId, Is.EqualTo(1));
        Assert.That(ReferenceData.OfficeOpeningDate, Is.EqualTo(new DateOnly(2009, 1, 1)));
        Assert.That(ReferenceData.TaxStartDate, Is.EqualTo(ReferenceData.OfficeOpeningDate));
    }

    [Test]
    public void Every_product_has_the_terms_of_R8_and_R9()
    {
        Assert.That(ReferenceData.ProductTerms.InterestCompoundingPeriodType, Is.EqualTo(4));
        Assert.That(ReferenceData.ProductTerms.InterestPostingPeriodType, Is.EqualTo(4));
        Assert.That(ReferenceData.ProductTerms.InterestCalculationType, Is.EqualTo(1));
        Assert.That(ReferenceData.ProductTerms.InterestCalculationDaysInYearType, Is.EqualTo(365));
        Assert.That(ReferenceData.ProductTerms.AccountingRule, Is.EqualTo(2));
    }
}
