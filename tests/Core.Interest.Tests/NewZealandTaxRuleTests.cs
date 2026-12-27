using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R9 to R11: New Zealand's resident withholding tax. Its figures were worked out by hand.</summary>
public sealed class NewZealandTaxRuleTests
{
    private static readonly NewZealandTaxRule Rule = new();
    private static readonly BusinessDate First = BusinessDate.Of(2026, 11, 1);
    private static readonly TaxNumber Number = TaxNumber.Of("49091850");

    [Test]
    public void The_word_of_the_rule() => Assert.That(Rule.Word, Is.EqualTo("nzRwt"));

    /// <summary>R9. The first six are the examples of Inland Revenue's file specification, section 4.3.</summary>
    [TestCase("49091850", "49091850")]
    [TestCase("35901981", "35901981")]
    [TestCase("49098576", "49098576")]
    [TestCase("136410132", "136410132")]
    [TestCase("136410133", null, Description = "the check digit")]
    [TestCase("9125568", null, Description = "seven digits")]
    [TestCase("09125568", null, Description = "below the range, with another check digit")]
    [TestCase("09999996", null, Description = "below the range alone: its check digit is right")]
    [TestCase("049091850", "49091850", Description = "a zero before it")]
    [TestCase("88888888", null, Description = "ten by both sets of weights")]
    [TestCase("10000009", "10000009")]
    [TestCase("199999990", "199999990")]
    [TestCase("200000001", null, Description = "above the range, with another check digit")]
    [TestCase("200000005", null, Description = "above the range alone: its check digit is right")]
    [TestCase("49-091-850", null)]
    [TestCase("4909185", null)]
    [TestCase("0049091850", null, Description = "ten digits")]
    [TestCase("", null)]
    [TestCase(null, null)]
    [TestCase("ABCDEFGH", null)]
    [TestCase("4909185O", null)]
    [TestCase(" 49091850", null)]
    public void An_IRD_number_is_read(string? text, string? number) => Assert.That(Rule.Read(text)?.Value, Is.EqualTo(number));

    /// <summary>R10: tax data that may be.</summary>
    [TestCase(CustomerKind.Person, false, null, false)]
    [TestCase(CustomerKind.Person, true, null, false)]
    [TestCase(CustomerKind.Person, true, "10.5", false)]
    [TestCase(CustomerKind.Person, true, "17.5", false)]
    [TestCase(CustomerKind.Person, true, "30", false)]
    [TestCase(CustomerKind.Person, true, "33", false)]
    [TestCase(CustomerKind.Person, true, "39", false)]
    [TestCase(CustomerKind.Person, true, null, true)]
    [TestCase(CustomerKind.Person, true, "17.5", true)]
    [TestCase(CustomerKind.Organisation, false, null, false)]
    [TestCase(CustomerKind.Organisation, true, null, false)]
    [TestCase(CustomerKind.Organisation, true, "28", false)]
    [TestCase(CustomerKind.Organisation, true, "33", false)]
    [TestCase(CustomerKind.Organisation, true, "39", false)]
    [TestCase(CustomerKind.Organisation, true, null, true)]
    public void Tax_data_that_may_be(CustomerKind kind, bool hasNumber, string? rate, bool exempt)
    {
        Assert.That(Rule.ReasonToRefuse(kind, Data(hasNumber, rate, exempt), First), Is.Null);
        Assert.That(Rule.ReasonToRefuse(kind, Data(hasNumber: false, "33", exempt: false), First), Is.Not.Null, "the rule does refuse");
    }

    /// <summary>R10: tax data that may not be, with the first word that applies.</summary>
    [TestCase(CustomerKind.Person, false, "17.5", false, "rateWithoutTaxNumber")]
    [TestCase(CustomerKind.Organisation, false, "28", false, "rateWithoutTaxNumber")]
    [TestCase(CustomerKind.Person, false, "28", false, "rateWithoutTaxNumber")]
    [TestCase(CustomerKind.Person, false, "17.5", true, "rateWithoutTaxNumber")]
    [TestCase(CustomerKind.Person, false, null, true, "exemptWithoutTaxNumber")]
    [TestCase(CustomerKind.Organisation, false, null, true, "exemptWithoutTaxNumber")]
    [TestCase(CustomerKind.Person, true, "28", false, "rateNotOffered")]
    [TestCase(CustomerKind.Person, true, "45", false, "rateNotOffered")]
    [TestCase(CustomerKind.Person, true, "0", false, "rateNotOffered")]
    [TestCase(CustomerKind.Person, true, "17.25", false, "rateNotOffered")]
    [TestCase(CustomerKind.Person, true, "28", true, "rateNotOffered")]
    [TestCase(CustomerKind.Organisation, true, "17.5", false, "rateNotOffered")]
    [TestCase(CustomerKind.Organisation, true, "10.5", false, "rateNotOffered")]
    public void Tax_data_that_may_not_be(CustomerKind kind, bool hasNumber, string? rate, bool exempt, string word) =>
        Assert.That(Rule.ReasonToRefuse(kind, Data(hasNumber, rate, exempt), First), Is.EqualTo(word));

    /// <summary>R10 and R11: the table "The tax of an interest payment, by hand".</summary>
    [TestCase("NZD", "5.29", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "0.93")]
    [TestCase("NZD", "5.29", CustomerKind.Person, true, "10.5", false, Treatment.ChosenRate, "10.5", "0.56")]
    [TestCase("NZD", "5.29", CustomerKind.Person, true, "30", false, Treatment.ChosenRate, "30", "1.59")]
    [TestCase("NZD", "5.29", CustomerKind.Person, true, "39", false, Treatment.ChosenRate, "39", "2.06")]
    [TestCase("NZD", "5.29", CustomerKind.Person, true, null, false, Treatment.DefaultRate, "33", "1.75")]
    [TestCase("NZD", "5.29", CustomerKind.Person, false, null, false, Treatment.NoTaxNumber, "45", "2.38")]
    [TestCase("NZD", "5.29", CustomerKind.Organisation, true, null, false, Treatment.DefaultRate, "28", "1.48")]
    [TestCase("NZD", "5.29", CustomerKind.Organisation, false, null, false, Treatment.NoTaxNumber, "45", "2.38")]
    [TestCase("NZD", "5.29", CustomerKind.Organisation, true, null, true, Treatment.Exempt, null, "0.00")]
    [TestCase("NZD", "5.29", CustomerKind.Person, true, "17.5", true, Treatment.Exempt, null, "0.00")]
    [TestCase("NZD", "0.60", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "0.11")]
    [TestCase("NZD", "31.00", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "5.43")]
    [TestCase("NZD", "0.20", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "0.04")]
    [TestCase("NZD", "0.03", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "0.01")]
    [TestCase("NZD", "0.02", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "0.00")]
    [TestCase("NZD", "0.02", CustomerKind.Person, false, null, false, Treatment.NoTaxNumber, "45", "0.01")]
    [TestCase("NZD", "0.01", CustomerKind.Person, false, null, false, Treatment.NoTaxNumber, "45", "0.00")]
    [TestCase("USD", "100.00", CustomerKind.Person, true, "33", false, Treatment.ChosenRate, "33", "33.00")]
    [TestCase("JPY", "30", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "5")]
    [TestCase("JPY", "10", CustomerKind.Person, false, null, false, Treatment.NoTaxNumber, "45", "5")]
    [TestCase("KWD", "1.234", CustomerKind.Person, true, "17.5", false, Treatment.ChosenRate, "17.5", "0.216")]
    public void What_is_withheld_from_an_interest_payment(
        string currency, string interest, CustomerKind kind, bool hasNumber, string? chosen, bool exempt, Treatment treatment, string? rate, string tax)
    {
        foreach (var date in new[] { First, BusinessDate.Of(2036, 11, 1) })
        {
            var its = Withheld.From(MoneyOf(interest, currency), kind, Data(hasNumber, chosen, exempt), date, Rule);

            Assert.That((its.Treatment, its.Rate?.ToString(), its.Tax), Is.EqualTo((treatment, rate, MoneyOf(tax, currency))));
        }
    }

    [Test]
    public void A_customer_with_no_tax_data_is_one_who_gave_nothing() =>
        Assert.That(Rule.Treat(CustomerKind.Person, null, First), Is.EqualTo(TaxTreatment.At(Treatment.NoTaxNumber, TaxRate.Of(45m))));

    [Test]
    public void The_tax_at_a_rate_with_two_decimal_places() =>
        Assert.That(Rule.TaxOf(MoneyOf("5.29", "NZD"), TaxRate.Of(12.34m)), Is.EqualTo(MoneyOf("0.65", "NZD")));

    /// <summary>R8: no other code of the core names the rule or a rate of it. The rates are looked for in what is code: not in a comment, and not in a text.</summary>
    [Test]
    public void Nothing_outside_the_namespace_of_tax_names_RWT_and_nothing_but_the_rule_holds_a_rate_of_it()
    {
        var elsewhere = typeof(NewZealandTaxRule).Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MyBank.Core.Interest.Tax", StringComparison.Ordinal) != true);
        Assert.That(
            elsewhere.SelectMany(type => type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Select(its => its.Name).Append(type.Name))
                .Where(name => name.Contains("Rwt", StringComparison.OrdinalIgnoreCase) || name.Contains("NewZealand", StringComparison.Ordinal)),
            Is.Empty);

        var (itself, folder) = ($"{nameof(NewZealandTaxRule)}.cs", Path.Combine(RepositoryRoot.Find(), "src", "Core.Interest"));
        var holds = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => File.ReadLines(file).Any(line => ARate().IsMatch(CommentOrText().Replace(line, string.Empty))))
            .Select(Path.GetFileName);
        Assert.That(holds, Is.EqualTo(new[] { itself }));
    }

    private static Regex ARate() => new(@"(?<![\w.])(10\.5|17\.5|28|30|33|39|45)(\.0+)?m?(?![\w.])", RegexOptions.CultureInvariant);

    private static Regex CommentOrText() => new("//.*$|\"[^\"]*\"", RegexOptions.CultureInvariant);

    private static TaxData Data(bool hasNumber, string? rate, bool exempt) =>
        new(hasNumber ? Number : null, rate is null ? null : TaxRate.Of(decimal.Parse(rate, CultureInfo.InvariantCulture)), exempt);

    private static Money MoneyOf(string amount, string currency) => Money.Of(decimal.Parse(amount, CultureInfo.InvariantCulture), Currency.FromCode(currency));
}
