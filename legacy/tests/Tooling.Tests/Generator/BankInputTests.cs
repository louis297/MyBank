namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG3 R1, R2: the input of a bank, and the default bank.</summary>
public sealed class BankInputTests
{
    [Test]
    public void The_default_bank_has_the_seed_1_the_first_business_date_2026_11_01_and_100_customers()
    {
        var bank = BankInput.Default;

        Assert.That(bank.Seed, Is.EqualTo(1));
        Assert.That(bank.FirstBusinessDate, Is.EqualTo(new DateOnly(2026, 11, 1)));
        Assert.That(bank.Customers, Is.EqualTo(100));
        Assert.That(bank.DirtyData, Is.False);
    }

    /// <summary>MG6 R2.</summary>
    [Test]
    public void The_migration_bank_differs_from_the_default_bank_in_300_customers_and_in_dirty_data()
    {
        var bank = BankInput.Migration;

        Assert.That((bank.Seed, bank.FirstBusinessDate, bank.Customers, bank.DirtyData), Is.EqualTo((1, new DateOnly(2026, 11, 1), 300, true)));
    }

    /// <summary>MG6 R1: a bank with dirty data has accounts dated up to 600 days before its first business date.</summary>
    [TestCase("2010-12-31", false)]
    [TestCase("2011-01-01", true)]
    public void With_dirty_data_the_first_business_date_is_not_before_2011(string first, bool exists)
    {
        var date = DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture);

        Assert.That(BankInput.Create(1, date, 100, dirtyData: true) is not null, Is.EqualTo(exists));
        Assert.That(BankInput.Create(1, date, 100), Is.Not.Null);
    }

    [TestCase(-1L, "2026-11-01", 100)]
    [TestCase(2_147_483_648L, "2026-11-01", 100)]
    [TestCase(1L, "2008-12-31", 100)]
    [TestCase(1L, "2026-11-01", 0)]
    [TestCase(1L, "2026-11-01", 20_001)]
    public void Values_outside_the_limits_give_no_input(long seed, string date, int customers)
    {
        Assert.That(BankInput.Create(seed, DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), customers), Is.Null);
    }

    [TestCase(0L, "2009-01-01", 1)]
    [TestCase(2_147_483_647L, "2026-11-01", 20_000)]
    public void Values_at_the_limits_give_an_input(long seed, string date, int customers)
    {
        var input = BankInput.Create(seed, DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), customers);

        Assert.That(input, Is.Not.Null);
        Assert.That(input!.Seed, Is.EqualTo(seed));
        Assert.That(input.Customers, Is.EqualTo(customers));
    }

    [Test]
    public void Two_inputs_with_the_same_values_are_equal()
    {
        Assert.That(BankInput.Create(1, new DateOnly(2026, 11, 1), 100), Is.EqualTo(BankInput.Default));
        Assert.That(BankInput.Create(2, new DateOnly(2026, 11, 1), 100), Is.Not.EqualTo(BankInput.Default));
        Assert.That(BankInput.Create(1, new DateOnly(2026, 11, 1), 100, dirtyData: true), Is.Not.EqualTo(BankInput.Default));
    }
}
