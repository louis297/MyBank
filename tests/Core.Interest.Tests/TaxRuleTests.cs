using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R8 and R15, for their domain code: a tax number, a tax rate, the reference of a tax, and the bounds that a tax rule is held to, whichever it is.</summary>
public sealed class TaxRuleTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly BusinessDate First = BusinessDate.Of(2026, 12, 1);

    [TestCase("49091850", true)]
    [TestCase("T1234", true)]
    [TestCase("A", true)]
    [TestCase("12345678901234567890", true)]
    [TestCase("123456789012345678901", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    [TestCase("t1234", false)]
    [TestCase("49-091-850", false)]
    [TestCase("49091850 ", false)]
    [TestCase("\u0664", false)]
    public void A_tax_number_is_1_to_20_capital_letters_and_digits(string? text, bool isOne)
    {
        Assert.That(TaxNumber.TryOf(text, out var number), Is.EqualTo(isOne));
        Assert.That(number?.Value, Is.EqualTo(isOne ? text : null));
    }

    [Test]
    public void A_tax_number_does_not_write_itself()
    {
        var number = TaxNumber.Of("49091850");

        Assert.That($"{number} {new TaxData(number, null, Exempt: false)}", Does.Not.Contain("49091850"));
        Assert.That(number, Is.EqualTo(TaxNumber.Of("49091850")).And.Not.EqualTo(TaxNumber.Of("35901981")));
    }

    [TestCase("17.5", true)]
    [TestCase("33", true)]
    [TestCase("0", true)]
    [TestCase("100", true)]
    [TestCase("12.34", true)]
    [TestCase("17.255", false)]
    [TestCase("-1", false)]
    [TestCase("100.01", false)]
    public void A_tax_rate_is_from_0_to_100_with_at_most_two_decimal_places(string text, bool isOne)
    {
        var value = decimal.Parse(text, CultureInfo.InvariantCulture);

        Assert.That(TaxRate.TryOf(value, out var rate), Is.EqualTo(isOne));
        Assert.That(rate?.Value, Is.EqualTo(isOne ? value : null));
        Assert.That(TaxRate.TryRead(text, out var read), Is.EqualTo(isOne));
        Assert.That(read, Is.EqualTo(rate));
    }

    [TestCase("")]
    [TestCase(null)]
    [TestCase("017.5")]
    [TestCase("17,5")]
    [TestCase("17.")]
    [TestCase(".5")]
    [TestCase("+17.5")]
    [TestCase(" 17.5")]
    [TestCase("1e1")]
    [TestCase("17.500")]
    public void A_text_that_is_not_written_as_a_rate_is_none(string? text)
    {
        Assert.That(TaxRate.TryRead("17.5", out _), Is.True);
        Assert.That(TaxRate.TryRead(text, out var rate), Is.False);
        Assert.That(rate, Is.Null);
    }

    [Test]
    [SetCulture("de-DE")]
    public void A_tax_rate_writes_itself_with_a_point_and_no_zero_at_the_end_in_any_culture()
    {
        Assert.That(TaxRate.Of(17.50m).ToString(), Is.EqualTo("17.5"));
        Assert.That(TaxRate.Of(33.00m).ToString(), Is.EqualTo("33"));
        Assert.That(TaxRate.Of(12.34m).ToString(), Is.EqualTo("12.34"));
        Assert.That(TaxRate.Of(0m).ToString(), Is.EqualTo("0"));
        Assert.That(TaxRate.Of(17.50m), Is.EqualTo(TaxRate.Of(17.5m)));
    }

    [Test]
    public void A_treatment_has_a_rate_unless_it_is_exempt()
    {
        Assert.That((TaxTreatment.Exempt.Treatment, TaxTreatment.Exempt.Rate), Is.EqualTo((Treatment.Exempt, (TaxRate?)null)));
        Assert.That(() => TaxTreatment.At(Treatment.Exempt, TaxRate.Of(0m)), Throws.ArgumentException);
        Assert.That(Enum.GetValues<Treatment>().Select(its => its.Word()), Is.EqualTo(new[] { "chosenRate", "defaultRate", "noTaxNumber", "exempt" }));
    }

    [Test]
    public void The_reference_of_a_tax()
    {
        Assert.That(InterestReferences.OfATax(First, AccountId.Of(45)), Is.EqualTo(PostingReference.Of("INT-TAX-2026-12-01-45")));
        Assert.That(InterestReferences.OfATax(First, AccountId.Of(9_999_999_999_999_999)).Value, Has.Length.EqualTo(35));
        Assert.That(() => InterestReferences.OfATax(First, AccountId.Of(10_000_000_000_000_000)), Throws.ArgumentException);
    }

    [Test]
    public void What_is_withheld_is_what_the_rule_gives()
    {
        var (rule, number) = (new FlatTaxRule(), TaxNumber.Of("T1234"));

        Assert.That(Of(new TaxData(number, null, Exempt: false)), Is.EqualTo((Treatment.DefaultRate, TaxRate.Of(10m), NzdOf(0.58m))));
        Assert.That(Of(null), Is.EqualTo((Treatment.NoTaxNumber, TaxRate.Of(20m), NzdOf(1.16m))));
        Assert.That(Of(TaxData.Nothing), Is.EqualTo((Treatment.NoTaxNumber, TaxRate.Of(20m), NzdOf(1.16m))));
        Assert.That(Of(new TaxData(number, null, Exempt: true)), Is.EqualTo((Treatment.Exempt, (TaxRate?)null, NzdOf(0m))));

        (Treatment, TaxRate?, Money) Of(TaxData? taxData)
        {
            var its = Withheld.From(NzdOf(5.82m), CustomerKind.Person, taxData, First, rule);
            return (its.Treatment, its.Rate, its.Tax);
        }
    }

    [Test]
    public void A_rule_that_gives_a_tax_in_another_currency_below_zero_or_of_more_than_the_interest_is_a_fault()
    {
        Assert.That(() => From(Money.Of(0.58m, Currency.FromCode("USD"))), Throws.InvalidOperationException);
        Assert.That(() => From(NzdOf(-0.01m)), Throws.InvalidOperationException);
        Assert.That(() => From(NzdOf(5.83m)), Throws.InvalidOperationException);
        Assert.That(From(NzdOf(0m)).Tax, Is.EqualTo(NzdOf(0m)));
        Assert.That(From(NzdOf(5.82m)).Tax, Is.EqualTo(NzdOf(5.82m)));

        static Withheld From(Money tax) => Withheld.From(NzdOf(5.82m), CustomerKind.Person, null, First, new RuleOfATest(tax));
    }

    [Test]
    public void Nothing_is_withheld_from_no_interest()
    {
        Assert.That(() => Withheld.From(NzdOf(0m), CustomerKind.Person, null, First, new FlatTaxRule()), Throws.ArgumentException);
        Assert.That(() => Withheld.From(NzdOf(-1m), CustomerKind.Person, null, First, new FlatTaxRule()), Throws.ArgumentException);
    }

    /// <summary>The second rule, which the tests of what is withheld are run by too.</summary>
    [Test]
    public void The_rule_flat_reads_another_tax_number_lets_nobody_choose_and_has_two_tables()
    {
        var rule = new FlatTaxRule();
        var given = new TaxData(rule.Read("T1234"), null, Exempt: false);

        Assert.That((rule.Read("T1234")?.Value, rule.Read("49091850")), Is.EqualTo(("T1234", (TaxNumber?)null)));
        Assert.That(rule.ReasonToRefuse(CustomerKind.Person, given with { ChosenRate = TaxRate.Of(17.5m) }, First), Is.EqualTo("noChoice"));
        Assert.That(rule.ReasonToRefuse(CustomerKind.Person, given, First), Is.Null);
        foreach (var kind in Enum.GetValues<CustomerKind>())
        {
            Assert.That(rule.Treat(kind, given, BusinessDate.Of(2026, 12, 31)), Is.EqualTo(TaxTreatment.At(Treatment.DefaultRate, TaxRate.Of(10m))));
            Assert.That(rule.Treat(kind, given, BusinessDate.Of(2027, 1, 1)), Is.EqualTo(TaxTreatment.At(Treatment.DefaultRate, TaxRate.Of(15m))));
        }
    }

    private static Money NzdOf(decimal amount) => Money.Of(amount, Nzd);
}
