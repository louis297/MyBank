namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG3 R5 to R9: customers and accounts, and LG3 R1: no plan before the first business date.</summary>
public sealed class CustomersAndAccountsTests
{
    private static readonly DateOnly First = new(2026, 11, 1);

    /// <summary>R6's table: customer, NZD account, USD account.</summary>
    public static readonly (string Customer, string Name, string Nzd, string Usd)[] Corporate =
    [
        ("C000001", "Demo Corporate 1 Limited", "99-0001-0000002-000", "99-0001-0000002-001"),
        ("C000002", "Demo Corporate 2 Limited", "99-0001-0000010-000", "99-0001-0000010-001"),
        ("C000003", "Demo Corporate 3 Limited", "99-0001-0000029-000", "99-0001-0000029-001"),
    ];

    private static IEnumerable<BankInput> CorporateInputs =>
    [
        BankInput.Default,
        Banks.SeedTwo,
        BankInput.Create(1, First, 1)!,
        BankInput.Create(1, First, 2_000)!,
    ];

    [Test]
    public void The_first_plan_of_the_default_bank_opens_103_customers_in_order_and_the_first_three_are_the_entities()
    {
        var customers = Generator.PlanOf(BankInput.Default, First).Steps
            .Where(step => step.Kind == StepKind.OpenCustomer).Select(step => step.Customer!).ToArray();

        Assert.That(customers.Select(customer => customer.Number), Is.EqualTo(Enumerable.Range(1, 103).Select(n => $"C{n:D6}")));
        Assert.That(customers.Take(3).Select(customer => (customer.Kind, customer.FullName)), Is.EqualTo(Corporate.Select(row => (CustomerKind.Entity, (string?)row.Name))));
        Assert.That(customers.Skip(3).Select(customer => customer.Kind), Has.All.EqualTo(CustomerKind.Person));
        Assert.That(customers.Select(customer => customer.OpenedOn), Has.All.EqualTo(First));
    }

    [TestCaseSource(nameof(CorporateInputs))]
    public void The_six_corporate_accounts_have_the_numbers_and_products_of_R6_and_are_opened_on_the_first_business_date(BankInput input)
    {
        var accounts = Generator.PlanOf(input, First).Steps
            .Where(step => step.Kind == StepKind.OpenAccount && step.Account!.Corporate)
            .Select(step => step.Account!).ToArray();

        var expected = Corporate.SelectMany(row => new[] { (row.Customer, row.Nzd, "CNZD"), (row.Customer, row.Usd, "CUSD") });
        Assert.That(accounts.Select(account => (account.Customer.Number, account.Number.ToString(), account.Product.ShortName)), Is.EqualTo(expected));
        Assert.That(accounts.Select(account => account.OpenedOn), Has.All.EqualTo(First));
        Assert.That(accounts.Select(account => account.InUse), Has.All.True);
    }

    [Test]
    public void C000004_has_0000037_on_SNZD_and_C000008_has_0000088()
    {
        var accounts = Banks.AccountsOf(BankInput.Default).ToArray();

        var first = accounts.Single(account => account.Customer.Number == "C000004" && account.Product.ShortName == "SNZD");
        var eighth = accounts.Single(account => account.Customer.Number == "C000008" && account.Product.ShortName == "SNZD");
        Assert.That(first.Number.ToString(), Is.EqualTo("99-0001-0000037-000"));
        Assert.That(eighth.Number.ToString(), Is.EqualTo("99-0001-0000088-000"));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_account_number_reads_back_is_given_once_and_its_base_and_suffix_follow_its_customer_and_product(BankInput input)
    {
        var accounts = Banks.AccountsOf(input).ToArray();
        Assert.That(accounts, Is.Not.Empty);

        foreach (var account in accounts)
        {
            var text = account.Number.ToString();
            Assert.That(AccountNumber.Read(text).Number, Is.EqualTo(account.Number), text);
            var expected = account.Number.Suffix switch
            {
                "000" => new[] { "SNZD", "CNZD" },
                "001" => ["SUSD", "CUSD"],
                _ => [],
            };
            Assert.That(expected, Does.Contain(account.Product.ShortName), text);
        }

        Assert.That(accounts.Select(account => account.Number.ToString()), Is.Unique);
        foreach (var group in accounts.GroupBy(account => account.Number.Base))
        {
            Assert.That(group.Select(account => account.Customer.Number).Distinct().Count(), Is.EqualTo(1), group.Key);
        }

        foreach (var group in accounts.GroupBy(account => account.Customer.Number))
        {
            Assert.That(group.Select(account => account.Number.Base).Distinct().Count(), Is.EqualTo(1), group.Key);
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_ordinary_customer_is_a_person_with_two_names_from_the_lists_and_products_follow_the_kind(BankInput input)
    {
        var customers = Banks.CustomersOf(input).ToArray();
        Assert.That(customers, Has.Length.GreaterThan(103));

        foreach (var customer in customers.Skip(3))
        {
            Assert.That(customer.Kind, Is.EqualTo(CustomerKind.Person), customer.Number);
            Assert.That(Names.Given, Does.Contain(customer.GivenName), customer.Number);
            Assert.That(Names.Family, Does.Contain(customer.FamilyName), customer.Number);
            Assert.That(customer.FullName, Is.Null, customer.Number);
        }

        Assert.That(Names.Given.Concat(Names.Family), Has.None.Contains(' '));
        Assert.That(Names.Given, Has.Count.EqualTo(40));
        Assert.That(Names.Family, Has.Count.EqualTo(40));
        foreach (var account in Banks.AccountsOf(input))
        {
            var savings = account.Product.ShortName.StartsWith('S');
            Assert.That(savings, Is.EqualTo(account.Customer.Kind == CustomerKind.Person), account.Number.ToString());
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Customer_numbers_go_on_without_a_gap_and_each_later_date_opens_from_0_to_2(BankInput input)
    {
        var expected = 1;
        var counts = new HashSet<int>();
        foreach (var plan in Banks.PlansOf(input))
        {
            var opened = plan.Steps.Where(step => step.Kind == StepKind.OpenCustomer).Select(step => step.Customer!).ToArray();
            foreach (var customer in opened)
            {
                Assert.That(customer.Number, Is.EqualTo($"C{expected++:D6}"));
                Assert.That(customer.OpenedOn, Is.EqualTo(plan.Date));
            }

            if (plan.Date != First)
            {
                Assert.That(opened, Has.Length.InRange(0, 2), plan.Date.ToString());
                counts.Add(opened.Length);
            }
        }

        Assert.That(counts, Is.EquivalentTo(new[] { 0, 1, 2 }));
    }

    [Test]
    public void In_a_bank_of_2000_customers_the_rates_and_distances_of_R7_and_R8_hold()
    {
        var input = BankInput.Create(1, First, 2_000)!;
        var plans = Generator.Plans(input).Take(Banks.Dates).ToArray();
        var accounts = plans.SelectMany(plan => plan.Steps).Where(step => step.Kind == StepKind.OpenAccount).Select(step => step.Account!).ToArray();
        var ordinary = accounts.Where(account => !account.Corporate).ToArray();

        var firstDay = ordinary.Where(account => account.Customer.OpenedOn == First).ToArray();
        var withUsd = firstDay.Where(account => account.Product.ShortName == "SUSD").ToArray();
        Assert.That(withUsd.Length * 100.0 / 2_000, Is.InRange(15, 25));
        var distances = withUsd.Select(account => account.OpenedOn.DayNumber - account.Customer.OpenedOn.DayNumber).ToHashSet();
        Assert.That(distances, Is.EquivalentTo(Enumerable.Range(0, 14)));
        Assert.That(
            ordinary.Where(account => account.Product.ShortName == "SUSD")
                .Select(account => account.OpenedOn.DayNumber - account.Customer.OpenedOn.DayNumber),
            Has.All.InRange(0, 13));

        Assert.That(ordinary.Count(account => !account.InUse) * 100.0 / ordinary.Length, Is.InRange(7, 13));

        foreach (var plan in plans.Skip(1))
        {
            Assert.That(plan.Steps.Count(step => step.Kind == StepKind.OpenCustomer), Is.InRange(0, 40), plan.Date.ToString());
        }
    }

    [Test]
    public void A_90001st_customer_is_refused()
    {
        Assert.That(PlannedCustomer.SerialOf(1), Is.EqualTo(0));
        Assert.That(PlannedCustomer.SerialOf(8), Is.EqualTo(8));
        Assert.That(PlannedCustomer.SerialOf(90_000), Is.LessThanOrEqualTo(AccountNumber.LastSerial));
        Assert.Throws<ToolingException>(() => PlannedCustomer.SerialOf(90_001));
    }

    [Test]
    public void The_plan_of_a_business_date_before_the_first_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Generator.PlanOf(BankInput.Default, new DateOnly(2026, 10, 31)));
    }
}
