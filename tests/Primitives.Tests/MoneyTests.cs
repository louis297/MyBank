using System.Reflection;

namespace MyBank.Primitives.Tests;

/// <summary>CH2 R2: money is an amount of one currency, made only in its form, and never rounded.</summary>
public class MoneyTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly Currency Jpy = Currency.FromCode("JPY");
    private static readonly Currency Kwd = Currency.FromCode("KWD");

    private static Money Nz(decimal amount) => Money.Of(amount, Nzd);

    [Test]
    public void Zeros_at_the_end_do_not_count()
    {
        Assert.That(Nz(10.50m), Is.EqualTo(Nz(10.5m)));
        Assert.That(Nz(10.5000m), Is.EqualTo(Nz(10.50m)));
        Assert.That(Nz(10.5000m).GetHashCode(), Is.EqualTo(Nz(10.5m).GetHashCode()));
        Assert.That(Nz(10.5000m) == Nz(10.50m), Is.True);
    }

    [TestCase("10.505", "NZD")]
    [TestCase("10.5", "JPY")]
    [TestCase("1.2345", "KWD")]
    [TestCase("1000000000000000.00", "NZD")]
    [TestCase("-1000000000000000", "JPY")]
    public void An_amount_outside_its_form_makes_no_money(string amount, string code)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);
        var currency = Currency.FromCode(code);

        Assert.That(Money.TryOf(value, currency, out var money), Is.False);
        Assert.That(money, Is.Null);
        Assert.That(() => Money.Of(value, currency), Throws.InstanceOf<ArgumentException>());
    }

    [TestCase("1050", "JPY")]
    [TestCase("1.234", "KWD")]
    [TestCase("0", "NZD")]
    [TestCase("-0.01", "NZD")]
    [TestCase("999999999999999.99", "NZD")]
    [TestCase("-999999999999999.99", "NZD")]
    public void An_amount_in_its_form_makes_money(string amount, string code)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        var money = Money.Of(value, Currency.FromCode(code));

        Assert.That(money.Amount, Is.EqualTo(value));
        Assert.That(money.Currency, Is.EqualTo(Currency.FromCode(code)));
    }

    [Test]
    public void A_result_past_fifteen_digits_fails()
    {
        Assert.That(() => Nz(999999999999999.99m) + Nz(0.01m), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => Nz(-999999999999999.99m) - Nz(0.01m), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Money_of_one_currency_adds_subtracts_negates_and_compares()
    {
        Assert.That(Nz(10.50m) + Nz(0.25m), Is.EqualTo(Nz(10.75m)));
        Assert.That(Nz(10.50m) - Nz(20.00m), Is.EqualTo(Nz(-9.50m)));
        Assert.That(-Nz(10.50m), Is.EqualTo(Nz(-10.50m)));
        Assert.That(Nz(10.50m) < Nz(10.51m), Is.True);
        Assert.That(Nz(10.51m) > Nz(10.50m), Is.True);
        Assert.That(Nz(10.50m) <= Nz(10.5m), Is.True);
        Assert.That(Nz(10.50m) >= Nz(10.5m), Is.True);
        Assert.That(Nz(10.50m).CompareTo(Nz(10.5000m)), Is.Zero);
    }

    [Test]
    public void Zero_is_zero_of_its_currency()
    {
        Assert.That(Money.Zero(Kwd), Is.EqualTo(Money.Of(0m, Kwd)));
        Assert.That(Money.Zero(Kwd).Currency, Is.EqualTo(Kwd));
    }

    [Test]
    public void Across_two_currencies_arithmetic_and_comparison_throw()
    {
        Assert.That(() => Nz(10.50m) + Money.Of(1.00m, Usd), Throws.InvalidOperationException);
        Assert.That(() => Nz(10.50m) - Money.Of(1.00m, Usd), Throws.InvalidOperationException);
        Assert.That(() => Nz(10.50m) < Money.Of(1.00m, Usd), Throws.InvalidOperationException);
        Assert.That(() => Nz(10.50m).CompareTo(Money.Of(1.00m, Usd)), Throws.InvalidOperationException);
    }

    [Test]
    public void Across_two_currencies_money_is_not_equal_and_asking_does_not_throw()
    {
        Assert.That(Nz(10.50m).Equals(Money.Of(10.50m, Usd)), Is.False);
        Assert.That(Nz(10.50m) == Money.Of(10.50m, Usd), Is.False);
        Assert.That(Money.Of(1050m, Jpy).Equals(Money.Of(1050m, Kwd)), Is.False);
    }

    [Test]
    public void No_public_member_divides_or_converts_and_a_factor_gives_no_money()
    {
        var members = typeof(Money).GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
        var names = members.Select(member => member.Name).ToList();

        Assert.That(names, Has.None.AnyOf("op_Division", "op_Modulus", "op_Implicit", "op_Explicit"));
        Assert.That(names, Has.None.Contains("Divi"));
        Assert.That(
            members.OfType<MethodInfo>().Where(method => method.Name.Contains("Multipl", StringComparison.Ordinal)).Select(method => method.ReturnType),
            Is.EqualTo(new[] { typeof(UnroundedAmount) }));
        Assert.That(typeof(Money).GetConstructors(), Is.Empty);
    }

    [Test]
    public void Money_times_a_factor_is_an_unrounded_amount()
    {
        Assert.That((Nz(1_940.71m) * 0.0001m).ToString(), Is.EqualTo("0.19407100"));
        Assert.That(Nz(1_940.71m) * 0.0001m, Is.EqualTo(UnroundedAmount.FromCalculation(0.194071m, Nzd)));
        Assert.That((Money.Of(1_000_000m, Jpy) * 0.00000273972603m).ToString(), Is.EqualTo("2.73972603"));
        Assert.That((Nz(-5.00m) * 0.125m).ToString(), Is.EqualTo("-0.62500000"));
        Assert.That(() => Nz(999999999999999.99m) * 2m, Throws.InstanceOf<ArgumentException>());
    }
}
