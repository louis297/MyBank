using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>
/// MG8 R24 to R26: how each figure of an account is held, and which allowed difference rules cover it. The run is from 2026-12-06 to 2027-01-04, so 26 days were
/// accrued for the payment of 2027-01-01, and a minor unit is 0.01.
/// </summary>
public sealed class ComparedAccountTests
{
    private static readonly AccountNumber Number = AccountNumber.Of("99-0001-0000037-000");
    private static readonly DatesOfARun Dates = DatesOfARun.Of(BusinessDate.Of(2026, 12, 5), BusinessDate.Of(2027, 1, 4));
    private static readonly BusinessDate Payment = BusinessDate.Of(2027, 1, 1);

    /// <summary>
    /// An account that pays 3.65%, whose customer chose 17.5%, and that the legacy bank posted no interest to yet. Both cores hold it open with 50.00 on hold and booked the same business, so the balances differ by what
    /// was paid and withheld alone. Interest and tax are those of the payment date.
    /// </summary>
    private static AccountOfARun Account(decimal coreInterest, decimal legacyInterest, decimal coreTax = 0, decimal legacyTax = 0, decimal before = 0) => new()
    {
        Number = Number,
        Currency = Currency.FromCode("NZD"),
        Rate = 3.65m,
        InterestOfItsOwn = null,
        HasTaxData = true,
        ChosenRate = 17.5m,
        RateOfTax = 17.5m,
        HasToBeDormant = false,
        FirstOpenedOn = BusinessDate.Of(2026, 12, 2),
        Dates = Dates,
        Core = new CoreSide(AccountState.Open, 1000m + coreInterest - coreTax, 50m, [new PaymentOnADate(Payment, coreInterest, coreTax)]),
        Legacy = new LegacySide(LegacyState.Open, 1000m + legacyInterest - legacyTax, 50m, before, [new PaymentOnADate(Payment, legacyInterest, legacyTax)]),
    };

    private static ComparedAccount Compare(AccountOfARun account)
    {
        var compared = ComparedAccount.Of(account);
        Assert.That(compared.Figures.Select(figure => figure.Figure).Distinct(), Is.SupersetOf(new[] { FigureOfARun.State, FigureOfARun.OnHold, FigureOfARun.Balance }), "the account is compared");
        return compared;
    }

    /// <summary>The ids of the rules that explain an account.</summary>
    private static IEnumerable<string> ExplainedBy(ComparedAccount compared) => compared.Rules.Where(rule => rule.Explains).Select(rule => rule.Rule);

    private static decimal? AmountOf(ComparedAccount compared, string rule) => compared.Rules.Single(its => its.Rule == rule).Amount;

    private static ComparedFigure Figure(ComparedAccount compared, FigureOfARun figure) => compared.Figures.Single(its => its.Figure == figure);

    [Test]
    public void What_is_the_same_in_both_cores_is_equal_and_no_rule_explains_it()
    {
        var compared = Compare(Account(31.00m, 31.00m, 5.43m, 5.43m));

        Assert.That(compared.Verdict, Is.EqualTo(Verdict.Equal));
        Assert.That(
            compared.Figures.Select(figure => $"{figure.Figure} {figure.Date} {figure.Core} {figure.Legacy} {figure.Verdict}"),
            Is.EqualTo(new[]
            {
                "State  open open Equal", "OnHold  50 50 Equal", "Interest 2027-01-01 31 31 Equal", "Tax 2027-01-01 5.43 5.43 Equal", "Balance  1025.57 1025.57 Equal",
            }));
        Assert.That(compared.Rules.Select(rule => (rule.Rule, rule.Explains)), Is.EqualTo(new[] { ("AD6", false), ("AD7", false) }));
    }

    // ---- AD5 and AD6: interest ----

    [TestCase("9.74", nameof(Verdict.Explained))]
    [TestCase("9.73", nameof(Verdict.Explained))]
    [TestCase("9.75", nameof(Verdict.Explained))]
    [TestCase("9.72", nameof(Verdict.Different))]
    [TestCase("9.76", nameof(Verdict.Different))]
    public void Interest_is_expected_to_be_lower_by_that_of_the_tax_withheld_before_within_a_unit_and_a_half(string coreInterest, string expected)
    {
        var verdict = Enum.Parse<Verdict>(expected);
        var compared = Compare(Account(Amount(coreInterest), 10.00m, before: 100.00m) with { ChosenRate = null });

        var interest = Figure(compared, FigureOfARun.Interest);
        Assert.That((interest.Verdict, interest.Expected, interest.Allowed), Is.EqualTo((verdict, (decimal?)-0.26m, (decimal?)0.015001m)));
        Assert.That(compared.Of(FigureOfARun.Balance), Is.EqualTo(Verdict.Explained), "the balance follows the interest, whatever the rules say of it");
        Assert.That(compared.Verdict, Is.EqualTo(verdict));
        Assert.That(ExplainedBy(compared), Is.EqualTo(verdict == Verdict.Explained ? new[] { "AD5", "AD6" } : []));
        Assert.That(AmountOf(compared, "AD5"), Is.EqualTo(0.26m));
        Assert.That(AmountOf(compared, "AD6"), Is.EqualTo(Math.Abs(Amount(coreInterest) - 9.74m)));
    }

    [TestCase("10.01", nameof(Verdict.Explained))]
    [TestCase("9.99", nameof(Verdict.Explained))]
    [TestCase("10.02", nameof(Verdict.Different))]
    public void With_no_tax_withheld_before_interest_differs_by_its_rounding_alone(string coreInterest, string expected)
    {
        var verdict = Enum.Parse<Verdict>(expected);
        var compared = Compare(Account(Amount(coreInterest), 10.00m));

        Assert.That(compared.Of(FigureOfARun.Interest), Is.EqualTo(verdict));
        Assert.That(compared.Rules.Select(rule => rule.Rule), Is.EqualTo(new[] { "AD6", "AD7" }), "AD5 does not cover it");
    }

    /// <summary>
    /// With 2.00 withheld before, 0.0052 less is expected, so a payment of one unit more is 0.0152 away. 0.015001 is the margin with no posting before, and each
    /// posting before adds 0.000013, for the 26 days at 3.65%. With 2.20 withheld it is 0.01572 away.
    /// </summary>
    [TestCase("2026-12-02", "2.00", "0.015001", nameof(Verdict.Different))]
    [TestCase("2026-11-01", "2.00", "0.015014", nameof(Verdict.Different))]
    [TestCase("2025-12-01", "2.00", "0.015157", nameof(Verdict.Different))]
    [TestCase("2025-03-11", "2.00", "0.015274", nameof(Verdict.Explained))]
    [TestCase("2025-03-11", "2.20", "0.015274", nameof(Verdict.Different))]
    public void Each_posting_before_the_migration_widens_the_margin_by_what_its_rounding_may_have_earned(string opened, string before, string allowed, string expected)
    {
        var day = DateOnly.Parse(opened, CultureInfo.InvariantCulture);

        var compared = Compare(Account(10.01m, 10.00m, before: Amount(before)) with { FirstOpenedOn = BusinessDate.Of(day.Year, day.Month, day.Day) });

        var interest = Figure(compared, FigureOfARun.Interest);
        Assert.That((interest.Verdict, interest.Allowed), Is.EqualTo((Enum.Parse<Verdict>(expected), (decimal?)Amount(allowed))));
    }

    [Test]
    public void Interest_that_is_equal_though_it_was_expected_to_differ_is_equal()
    {
        var compared = Compare(Account(10.00m, 10.00m, before: 1.00m));

        Assert.That(compared.Verdict, Is.EqualTo(Verdict.Equal));
        Assert.That(ExplainedBy(compared), Is.Empty);
    }

    [Test]
    public void Interest_on_another_date_than_the_payment_date_has_to_be_equal()
    {
        var account = Account(10.00m, 10.00m);
        var other = BusinessDate.Of(2026, 12, 15);

        var compared = Compare(account with
        {
            Core = account.Core with { Balance = account.Core.Balance + 0.01m, Payments = [new PaymentOnADate(other, 0.01m, 0), .. account.Core.Payments] },
        });

        var different = compared.Figures.Single(figure => figure.Verdict == Verdict.Different);
        Assert.That((different.Figure, different.Date, different.Core, different.Legacy, different.Expected, different.Allowed), Is.EqualTo((FigureOfARun.Interest, (BusinessDate?)other, "0.01", "0", (decimal?)0m, (decimal?)0m)));
        Assert.That(compared.Of(FigureOfARun.Interest), Is.EqualTo(Verdict.Different));
    }

    // ---- AD7: tax at the same rate ----

    [TestCase("5.43", nameof(Verdict.Explained))]
    [TestCase("5.41", nameof(Verdict.Explained))]
    [TestCase("5.42", nameof(Verdict.Equal))]
    [TestCase("5.44", nameof(Verdict.Different))]
    public void Tax_at_the_chosen_rate_differs_by_its_rounding_alone(string coreTax, string expected)
    {
        var verdict = Enum.Parse<Verdict>(expected);
        var compared = Compare(Account(31.00m, 31.00m, Amount(coreTax), 5.42m));

        var tax = Figure(compared, FigureOfARun.Tax);
        Assert.That((tax.Verdict, tax.Expected, tax.Allowed), Is.EqualTo((verdict, (decimal?)0m, (decimal?)0.01m)));
        Assert.That(ExplainedBy(compared), Is.EqualTo(verdict == Verdict.Explained ? new[] { "AD7" } : []));
        Assert.That(AmountOf(compared, "AD7"), Is.EqualTo(Math.Abs(Amount(coreTax) - 5.42m)));
    }

    [Test]
    public void Tax_follows_the_difference_of_the_interest()
    {
        var compared = Compare(Account(30.00m, 31.00m, 5.24m, 5.42m, before: 384.615m));

        var tax = Figure(compared, FigureOfARun.Tax);
        Assert.That((tax.Verdict, tax.Expected), Is.EqualTo((Verdict.Explained, (decimal?)-0.175m)));
        Assert.That(AmountOf(compared, "AD7"), Is.EqualTo(0.005m));
    }

    [Test]
    public void Tax_that_is_equal_is_equal_though_the_interest_is_not()
    {
        var compared = Compare(Account(30.98m, 31.00m, 5.42m, 5.42m));

        Assert.That((compared.Of(FigureOfARun.Tax), compared.Of(FigureOfARun.Interest)), Is.EqualTo((Verdict.Equal, Verdict.Different)));
    }

    /// <summary>A customer with tax data and no chosen rate, as an exempt one: no rule allows a difference.</summary>
    [Test]
    public void Tax_of_a_customer_with_tax_data_and_no_chosen_rate_has_to_be_equal()
    {
        var compared = Compare(Account(31.00m, 31.00m, 0m, 0.01m) with { ChosenRate = null });

        Assert.That(compared.Of(FigureOfARun.Tax), Is.EqualTo(Verdict.Different));
        Assert.That(compared.Rules.Select(rule => rule.Rule), Is.EqualTo(new[] { "AD6" }));
    }

    // ---- The balance ----

    [Test]
    public void The_balance_is_held_exactly_to_the_interest_and_the_tax()
    {
        var account = Account(10.00m, 10.01m, 4.50m, 1.75m) with { HasTaxData = false, ChosenRate = null, RateOfTax = 45m };

        var held = Compare(account);

        var balance = Figure(held, FigureOfARun.Balance);
        Assert.That((balance.Core, balance.Legacy, balance.Verdict, balance.Expected, balance.Allowed), Is.EqualTo(("1005.5", "1008.26", Verdict.Explained, (decimal?)-2.76m, (decimal?)0m)));

        var compared = Compare(account with { Core = account.Core with { Balance = 1005.51m } });

        Assert.That((compared.Of(FigureOfARun.Interest), compared.Of(FigureOfARun.Tax), compared.Of(FigureOfARun.Balance)), Is.EqualTo((Verdict.Explained, Verdict.Explained, Verdict.Different)));
        Assert.That(compared.Verdict, Is.EqualTo(Verdict.Different));
    }

    /// <summary>The balances are the same, and the interest is not: one core holds business that the other does not.</summary>
    [Test]
    public void A_balance_that_is_the_same_though_the_interest_is_not_is_different()
    {
        var account = Account(10.01m, 10.00m);

        var compared = Compare(account with { Core = account.Core with { Balance = account.Legacy.Balance } });

        Assert.That(compared.Of(FigureOfARun.Balance), Is.EqualTo(Verdict.Different));
    }

    // ---- AD3 and AD4: figures that are held to what the new core has to do by its own rules ----

    /// <summary>An organisation that the new core has to pay 560.0012.</summary>
    private static AccountOfARun WithNoRate(params PaymentOnADate[] legacy) => Account(560.00m, 0m, 156.80m) with
    {
        Rate = null,
        InterestOfItsOwn = 560.0012m,
        ChosenRate = 28m,
        RateOfTax = 28m,
        Legacy = new LegacySide(LegacyState.Open, 1000m + legacy.Sum(payment => payment.Interest), 50m, 0m, legacy),
    };

    [Test]
    public void An_account_that_the_legacy_bank_pays_nothing_is_held_to_what_the_new_core_has_to_pay_and_withhold()
    {
        var compared = Compare(WithNoRate());

        Assert.That(compared.Verdict, Is.EqualTo(Verdict.Explained));
        Assert.That(compared.Rules, Is.EqualTo(new[] { new RuleOfAnAccount("AD3", true, 560.00m) }), "neither AD6 nor AD7 covers it");
        var (interest, tax) = (Figure(compared, FigureOfARun.Interest), Figure(compared, FigureOfARun.Tax));
        Assert.That((interest.Expected, interest.Allowed), Is.EqualTo(((decimal?)560.0012m, (decimal?)0.005001m)));
        Assert.That((tax.Expected, tax.Allowed), Is.EqualTo(((decimal?)156.80m, (decimal?)0.005m)));
        Assert.That(Figure(compared, FigureOfARun.Balance).Expected, Is.EqualTo(403.20m));
    }

    /// <summary>Half a unit for the one rounding, and a ten-thousandth of one for those of the days. The tax is 28% of what was paid in each.</summary>
    [TestCase("560.0050", "156.80", nameof(Verdict.Explained), nameof(Verdict.Explained))]
    [TestCase("560.005001", "156.80", nameof(Verdict.Explained), nameof(Verdict.Explained))]
    [TestCase("560.005002", "156.80", nameof(Verdict.Different), nameof(Verdict.Explained))]
    [TestCase("559.99", "156.80", nameof(Verdict.Different), nameof(Verdict.Explained))]
    [TestCase("560.00", "156.81", nameof(Verdict.Explained), nameof(Verdict.Different))]
    [TestCase("560.00", "0", nameof(Verdict.Explained), nameof(Verdict.Different))]
    public void Its_interest_and_its_tax_are_within_half_a_unit(string hasToPay, string tax, string ofTheInterest, string ofTheTax)
    {
        var account = WithNoRate() with { InterestOfItsOwn = Amount(hasToPay) };

        var compared = Compare(account with { Core = account.Core with { Payments = [new PaymentOnADate(Payment, 560.00m, Amount(tax))] } });

        Assert.That((compared.Of(FigureOfARun.Interest), compared.Of(FigureOfARun.Tax)), Is.EqualTo((Enum.Parse<Verdict>(ofTheInterest), Enum.Parse<Verdict>(ofTheTax))));
    }

    [Test]
    public void Such_an_account_that_neither_core_paid_is_different_when_the_new_core_had_to_pay_it()
    {
        var account = WithNoRate();
        var unpaid = account with { Core = account.Core with { Balance = account.Legacy.Balance, Payments = [] } };

        Assert.That(Compare(unpaid).Verdict, Is.EqualTo(Verdict.Different));
        Assert.That(Compare(unpaid with { InterestOfItsOwn = 0.005m }).Verdict, Is.EqualTo(Verdict.Equal));
    }

    [Test]
    public void Such_an_account_that_the_legacy_bank_paid_is_different()
    {
        var compared = Compare(WithNoRate(new PaymentOnADate(Payment, 1.00m, 0m)));

        Assert.That(compared.Of(FigureOfARun.Interest), Is.EqualTo(Verdict.Different));
        Assert.That(ExplainedBy(compared), Is.Empty);
    }

    private static AccountOfARun WithNoTaxData(decimal interest, decimal coreTax, decimal legacyTax) =>
        Account(interest, interest, coreTax, legacyTax) with { HasTaxData = false, ChosenRate = null, RateOfTax = 45m };

    [Test]
    public void The_tax_of_a_customer_with_no_tax_data_is_held_to_the_rate_that_the_new_core_has_for_one()
    {
        var compared = Compare(WithNoTaxData(10.00m, 4.50m, 1.75m));

        Assert.That(compared.Verdict, Is.EqualTo(Verdict.Explained));
        Assert.That(compared.Rules, Is.EqualTo(new[] { new RuleOfAnAccount("AD4", true, 2.75m), new RuleOfAnAccount("AD6", false, 0m) }));
        var tax = Figure(compared, FigureOfARun.Tax);
        Assert.That((tax.Expected, tax.Allowed), Is.EqualTo(((decimal?)2.75m, (decimal?)0.005m)));
        Assert.That(Figure(compared, FigureOfARun.Balance).Expected, Is.EqualTo(-2.75m));
    }

    /// <summary>45% of 10.10 is 4.545, which rounds to 4.55. 4.54 is as near, and a mode of rounding is not what the comparison holds.</summary>
    [TestCase("10.00", "4.49", nameof(Verdict.Different))]
    [TestCase("10.00", "4.51", nameof(Verdict.Different))]
    [TestCase("10.10", "4.55", nameof(Verdict.Explained))]
    [TestCase("10.10", "4.54", nameof(Verdict.Explained))]
    [TestCase("10.10", "4.56", nameof(Verdict.Different))]
    [TestCase("10.00", "0", nameof(Verdict.Different), TestName = "A_customer_with_no_tax_data_from_whom_nothing_was_withheld_is_different")]
    [TestCase("10.00", "1.75", nameof(Verdict.Different), TestName = "A_customer_with_no_tax_data_who_was_taxed_as_the_legacy_bank_taxes_is_different")]
    [TestCase("0.01", "0", nameof(Verdict.Equal), TestName = "A_customer_with_no_tax_data_whose_tax_rounds_to_nothing_in_both_is_equal")]
    public void That_tax_is_within_half_a_unit_of_the_rate(string interest, string coreTax, string expected)
    {
        var verdict = Enum.Parse<Verdict>(expected);
        var compared = Compare(WithNoTaxData(Amount(interest), Amount(coreTax), interest == "0.01" ? 0 : 1.75m));

        Assert.That(compared.Of(FigureOfARun.Tax), Is.EqualTo(verdict));
        Assert.That(ExplainedBy(compared), Is.EqualTo(verdict == Verdict.Explained ? new[] { "AD4" } : []));
    }

    [Test]
    public void An_account_with_no_rate_and_no_tax_data_is_covered_by_AD3_alone()
    {
        var compared = Compare(WithNoRate() with { HasTaxData = false, ChosenRate = null });

        Assert.That(compared.Rules.Select(rule => rule.Rule), Is.EqualTo(new[] { "AD3" }));
    }

    // ---- Zero is none ----

    [Test]
    public void A_payment_of_zero_is_the_same_as_none()
    {
        var account = Account(0m, 0m);

        Assert.That(Compare(account with { Core = account.Core with { Payments = [] } }).Verdict, Is.EqualTo(Verdict.Equal));
        Assert.That(Compare(account with { Legacy = account.Legacy with { Payments = [] } }).Verdict, Is.EqualTo(Verdict.Equal));
    }

    // ---- The state and what is on hold ----

    [Test]
    public void An_account_that_has_to_be_dormant_and_is_open_in_the_legacy_bank_is_explained()
    {
        var account = Account(1.00m, 1.00m) with { HasToBeDormant = true };

        var compared = Compare(account with { Core = account.Core with { State = AccountState.Dormant } });

        Assert.That(compared.Verdict, Is.EqualTo(Verdict.Explained));
        Assert.That(ExplainedBy(compared), Is.EqualTo(new[] { "AD8" }));
        Assert.That(AmountOf(compared, "AD8"), Is.Null);
    }

    [Test]
    public void An_account_that_is_dormant_and_does_not_have_to_be_is_different()
    {
        var account = Account(1.00m, 1.00m);

        var compared = Compare(account with { Core = account.Core with { State = AccountState.Dormant } });

        var state = Figure(compared, FigureOfARun.State);
        Assert.That((state.Core, state.Legacy, state.Verdict, state.ExpectedState), Is.EqualTo(("dormant", "open", Verdict.Different, "open")));
        Assert.That(compared.Rules.Select(rule => rule.Rule), Has.None.EqualTo("AD8"));
    }

    [Test]
    public void An_account_that_has_to_be_dormant_and_is_open_in_both_cores_is_different()
    {
        var compared = Compare(Account(1.00m, 1.00m) with { HasToBeDormant = true });

        var state = Figure(compared, FigureOfARun.State);
        Assert.That((state.Core, state.Legacy, state.Verdict, state.ExpectedState), Is.EqualTo(("open", "open", Verdict.Different, "dormant")));
        Assert.That(compared.Rules.Single(rule => rule.Rule == "AD8").Explains, Is.False);
    }

    /// <summary>It was due, and was closed in both cores all the same.</summary>
    [Test]
    public void An_account_that_is_closed_in_both_cores_is_equal_whether_it_was_due_or_not([Values] bool due)
    {
        var account = Account(0m, 0m) with { HasToBeDormant = due };

        var compared = Compare(account with { Core = account.Core with { State = AccountState.Closed }, Legacy = account.Legacy with { State = LegacyState.Closed } });

        Assert.That(compared.Verdict, Is.EqualTo(Verdict.Equal));
        Assert.That(compared.Rules.Select(rule => rule.Rule), Has.None.EqualTo("AD8"));
    }

    [TestCase("closed", nameof(LegacyState.Open))]
    [TestCase("open", nameof(LegacyState.Closed))]
    [TestCase("dormant", nameof(LegacyState.Closed))]
    [TestCase("open", nameof(LegacyState.NotOpened))]
    public void Any_other_two_states_are_different(string core, string legacy)
    {
        var account = Account(1.00m, 1.00m);
        var state = core switch { "closed" => AccountState.Closed, "dormant" => AccountState.Dormant, _ => AccountState.Open };

        var compared = Compare(account with { Core = account.Core with { State = state }, Legacy = account.Legacy with { State = Enum.Parse<LegacyState>(legacy) } });

        var figure = Figure(compared, FigureOfARun.State);
        Assert.That((figure.Core, figure.Verdict, figure.Expected, figure.Allowed), Is.EqualTo((core, Verdict.Different, (decimal?)null, (decimal?)null)));
        Assert.That(figure.ExpectedState, Is.EqualTo(legacy switch { nameof(LegacyState.Open) => "open", nameof(LegacyState.Closed) => "closed", _ => null }));
        Assert.That(compared.Rules.Select(rule => rule.Rule), Has.None.EqualTo("AD8"));
    }

    [Test]
    public void What_is_on_hold_has_to_be_equal()
    {
        var account = Account(1.00m, 1.00m);

        var compared = Compare(account with { Legacy = account.Legacy with { OnHold = 0m } });

        var onHold = Figure(compared, FigureOfARun.OnHold);
        Assert.That((onHold.Core, onHold.Legacy, onHold.Verdict, onHold.Expected, onHold.Allowed), Is.EqualTo(("50", "0", Verdict.Different, (decimal?)0m, (decimal?)0m)));
        Assert.That(ExplainedBy(compared), Is.Empty);
    }

    private static decimal Amount(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
