namespace MyBank.Legacy.Tooling.Tests;

/// <summary>MG6 R7, R8: a tax number that passes, and the one each customer of a plan has.</summary>
public sealed class TaxNumberTests
{
    private static readonly DateOnly First = new(2026, 11, 1);

    [TestCase("49091850", true)]
    [TestCase("35901981", true)]
    [TestCase("49098576", true)]
    [TestCase("136410132", true)]
    [TestCase("136410133", false)]
    [TestCase("9125568", false)]
    public void The_tests_copy_of_PE4_R9_reads_the_values_of_the_spec(string text, bool passes) => Assert.That(IrdNumbers.Passes(text), Is.EqualTo(passes));

    [TestCase(4_909_185, "49091850")]
    [TestCase(3_590_198, "35901981")]
    [TestCase(4_909_857, "49098576")]
    [TestCase(13_641_013, "136410132")]
    public void A_base_gives_the_number_with_its_check_digit(int @base, string text) => Assert.That(TaxNumber.Make(@base)?.Text, Is.EqualTo(text));

    [Test]
    public void A_base_whose_two_passes_both_give_ten_has_no_number_and_every_other_one_that_passes()
    {
        var without = 0;
        for (var @base = TaxNumber.LeastBase; @base <= TaxNumber.MostBase; @base += 997)
        {
            var number = TaxNumber.Make(@base);
            if (IrdNumbers.CheckDigit(@base) is null)
            {
                without++;
                Assert.That(number, Is.Null, @base.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (number is null || !IrdNumbers.Passes(number.Text) || number.Text[0] == '0')
            {
                Assert.Fail($"The base {@base} gives {number?.Text ?? "nothing"}.");
            }
        }

        Assert.That(without, Is.GreaterThan(0));
    }

    /// <summary>R19.</summary>
    [TestCase(4_909_185, "49-091-850", "49091851")]
    [TestCase(13_641_013, "136-410-132", "136410133")]
    public void A_number_is_spelled_with_a_hyphen_before_each_three_digits_from_the_right_and_fails_with_its_last_digit_raised(int @base, string spelled, string failing)
    {
        var number = TaxNumber.Make(@base)!;

        Assert.That((number.Spelled, number.Failing), Is.EqualTo((spelled, failing)));
    }

    [Test]
    public void A_last_digit_of_9_is_raised_to_0()
    {
        var number = Enumerable.Range(TaxNumber.LeastBase, 100).Select(TaxNumber.Make).First(number => number?.Text[^1] == '9')!;

        Assert.That(number.Failing, Is.EqualTo(number.Text[..^1] + "0"));
        Assert.That(IrdNumbers.Passes(number.Failing), Is.False);
    }

    [TestCase(TaxNumber.LeastBase - 1)]
    [TestCase(TaxNumber.MostBase + 1)]
    public void A_base_outside_the_range_is_refused(int @base) => Assert.Throws<ArgumentOutOfRangeException>(() => TaxNumber.Make(@base));

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_customer_of_a_clean_bank_has_a_number_that_passes_and_no_two_have_the_same(BankInput input)
    {
        foreach (var plan in Banks.PlansOf(input))
        {
            var opened = plan.Steps.Where(step => step.Kind == StepKind.OpenCustomer).Select(step => step.Customer!.Number);
            Assert.That(plan.Steps.Where(step => step.Kind == StepKind.TaxNumber).Select(step => step.Customer!.Number), Is.EqualTo(opened), plan.Date.ToString());
        }

        var numbers = Banks.StepsOf(input).Where(item => item.Step.Kind == StepKind.TaxNumber).Select(item => item.Step.TaxNumber!).ToArray();
        Assert.That(numbers, Is.Not.Empty);
        Assert.That(numbers.Where(number => !IrdNumbers.Passes(number)), Is.Empty);
        Assert.That(numbers, Is.Unique);
        Assert.That(numbers.Select(number => number.Length).Distinct(), Is.EquivalentTo(new[] { 8, 9 }));
    }

    [Test]
    public void The_first_plan_of_the_default_bank_has_431_steps_the_328_of_before_and_the_tax_numbers_after_them()
    {
        var lines = Generator.PlanOf(BankInput.Default, First).Steps.Select(step => step.Line).ToArray();

        Assert.That(lines, Has.Length.EqualTo(431));
        var before = System.Text.Encoding.UTF8.GetBytes(string.Concat(lines.Take(328).Select(line => line + "\n")));
        Assert.That(
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(before)),
            Is.EqualTo("89b829c432ab218975ce8e22a749798ab9a4feb22adad154e7dc0b02997a1b4d"));
        Assert.That(lines[328], Does.StartWith("GEN-20261101-00329 tax-number C000001 "));
        Assert.That(lines[430], Does.StartWith("GEN-20261101-00431 tax-number C000103 "));
    }
}
