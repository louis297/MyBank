using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG3 R16 to R19: the order of a plan, its references, its text, and the same bank.</summary>
public sealed partial class PlanTests
{
    private static readonly DateOnly First = new(2026, 11, 1);

    /// <summary>
    /// R19: the SHA-256 of the texts of the default bank's first 60 plans, one after the other. A change that moves it
    /// changes the baseline, and is made on purpose, in the commit that changes it here.
    /// </summary>
    private const string SameBank = "76279942ff298bf77ffd6d9e65f6f286c023121a5adaf484695eac38bb68280f";

    [GeneratedRegex(@"^GEN-(?<date>[0-9]{8})-[0-9]{5} (open-customer C[0-9]{6} (entity [^ ].*|person [^ ]+ [^ ]+)|open-account 99-0001-[0-9]{7}-[0-9]{3} C[0-9]{6} (SNZD|SUSD|CNZD|CUSD)|(deposit|withdrawal|hold) 99-0001-[0-9]{7}-[0-9]{3} [0-9]+\.[0-9]{2} (NZD|USD)|release 99-0001-[0-9]{7}-[0-9]{3} GEN-[0-9]{8}-[0-9]{5}|close 99-0001-[0-9]{7}-[0-9]{3}|tax-number C[0-9]{6} [0-9]{8,9})$")]
    private static partial Regex LineForm();

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Customers_come_first_in_number_order_then_accounts_in_number_order_each_with_its_steps_together_and_last_the_tax_numbers(BankInput input)
    {
        foreach (var plan in Banks.PlansOf(input))
        {
            // MG6 R8, R20: the tax numbers are the last steps of a plan.
            var taxNumbers = plan.Steps.SkipWhile(step => step.Kind != StepKind.TaxNumber).ToArray();
            Assert.That(taxNumbers.Select(step => step.Kind), Has.All.EqualTo(StepKind.TaxNumber));
            Assert.That(taxNumbers.Select(step => step.Customer!.Number), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
            var steps = plan.Steps.Take(plan.Steps.Count - taxNumbers.Length).ToArray();
            var customers = steps.TakeWhile(step => step.Kind == StepKind.OpenCustomer).ToArray();
            Assert.That(customers.Select(step => step.Customer!.Number), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
            var rest = steps.Skip(customers.Length).ToArray();
            Assert.That(rest.Select(step => step.Kind), Has.None.EqualTo(StepKind.OpenCustomer));

            var numbers = rest.Select(step => step.Account!.Number.ToString()).ToArray();
            var groups = numbers.Select((number, index) => (number, index)).GroupBy(item => item.number).ToArray();
            Assert.That(groups.Select(group => group.Key), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
            foreach (var group in groups)
            {
                var indexes = group.Select(item => item.index).ToArray();
                Assert.That(indexes[^1] - indexes[0], Is.EqualTo(indexes.Length - 1), group.Key);
                var kinds = indexes.Select(index => rest[index].Kind).ToArray();
                if (kinds.Contains(StepKind.OpenAccount))
                {
                    Assert.That(kinds[0], Is.EqualTo(StepKind.OpenAccount), group.Key);
                }
                else if (kinds.Contains(StepKind.Release))
                {
                    Assert.That(kinds[0], Is.EqualTo(StepKind.Release), group.Key);
                }
            }
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void References_count_from_00001_carry_the_date_and_occur_in_one_plan_only(BankInput input)
    {
        var all = new HashSet<string>();
        foreach (var plan in Banks.PlansOf(input))
        {
            var date = plan.Date.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
            Assert.That(plan.Steps.Select(step => step.Reference), Is.EqualTo(Enumerable.Range(1, plan.Steps.Count).Select(n => $"GEN-{date}-{n:D5}")));
            foreach (var step in plan.Steps)
            {
                Assert.That(all.Add(step.Reference), Is.True, step.Reference);
            }
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_line_has_the_form_of_R18_and_the_text_is_the_lines_each_ending_with_a_line_feed(BankInput input)
    {
        foreach (var plan in Banks.PlansOf(input))
        {
            Assert.That(plan.Text, Is.EqualTo(string.Concat(plan.Steps.Select(step => step.Line + "\n"))));
            foreach (var step in plan.Steps)
            {
                Assert.That(step.Line, Does.Match(LineForm()), step.Reference);
                Assert.That(step.Line, Does.StartWith(step.Reference + " "));
            }
        }
    }

    [Test]
    public void The_first_the_104th_and_the_105th_lines_of_the_first_plan_are_those_of_R18()
    {
        var lines = Generator.PlanOf(BankInput.Default, First).Text.Split('\n');

        Assert.That(lines[0], Is.EqualTo("GEN-20261101-00001 open-customer C000001 entity Demo Corporate 1 Limited"));
        Assert.That(lines[3], Does.StartWith("GEN-20261101-00004 open-customer C000004 person "));
        Assert.That(lines[103], Is.EqualTo("GEN-20261101-00104 open-account 99-0001-0000002-000 C000001 CNZD"));
        Assert.That(lines[104], Is.EqualTo("GEN-20261101-00105 deposit 99-0001-0000002-000 250000.00 NZD"));
    }

    [Test]
    public void The_lines_of_a_release_and_a_closing_name_the_hold_and_the_account()
    {
        var steps = Banks.StepsOf(BankInput.Default).Select(item => item.Step).ToArray();

        var release = steps.First(step => step.Kind == StepKind.Release);
        var close = steps.First(step => step.Kind == StepKind.Close);
        Assert.That(release.Line, Is.EqualTo($"{release.Reference} release {release.Account!.Number} {release.HoldReference}"));
        Assert.That(close.Line, Is.EqualTo($"{close.Reference} close {close.Account!.Number}"));
    }

    [Test]
    public void An_amount_of_250000_is_written_250000_00_and_one_cent_0_01()
    {
        var nzd = CurrencyTable.Find("NZD")!;

        Assert.That(new PlanAmount(25_000_000, nzd).Text, Is.EqualTo("250000.00"));
        Assert.That(new PlanAmount(1, nzd).Text, Is.EqualTo("0.01"));
    }

    [Test]
    public void The_plan_of_the_30th_business_date_made_alone_is_the_30th_of_the_plans_made_one_after_the_other()
    {
        var alone = Generator.PlanOf(BankInput.Default, First.AddDays(29));

        Assert.That(alone.Text, Is.Not.Empty);
        Assert.That(alone.Text, Is.EqualTo(Banks.PlansOf(BankInput.Default)[29].Text));
    }

    [Test]
    public void The_text_of_every_plan_is_the_same_when_made_twice_and_the_seed_2_gives_another_with_the_same_corporate_accounts()
    {
        var once = Generator.Plans(BankInput.Default).Take(Banks.Dates).Select(plan => plan.Text).ToArray();
        var twice = Generator.Plans(BankInput.Default).Take(Banks.Dates).Select(plan => plan.Text).ToArray();
        Assert.That(twice, Is.EqualTo(once));

        var other = Generator.PlanOf(Banks.SeedTwo, First).Text;
        Assert.That(other, Is.Not.EqualTo(once[0]));
        string[] corporate =
        [
            "open-account 99-0001-0000002-000 C000001 CNZD", "open-account 99-0001-0000002-001 C000001 CUSD",
            "open-account 99-0001-0000010-000 C000002 CNZD", "open-account 99-0001-0000010-001 C000002 CUSD",
            "open-account 99-0001-0000029-000 C000003 CNZD", "open-account 99-0001-0000029-001 C000003 CUSD",
        ];
        foreach (var line in corporate)
        {
            Assert.That(other, Does.Contain(line));
        }
    }

    [Test]
    public void The_SHA_256_of_the_texts_of_the_default_banks_first_60_plans_is_the_figure_this_test_holds()
    {
        var text = string.Concat(Banks.PlansOf(BankInput.Default).Select(plan => plan.Text));

        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))), Is.EqualTo(SameBank));
    }

    [Test]
    public void A_plan_of_100000_steps_is_refused()
    {
        var step = Generator.PlanOf(BankInput.Default, First).Steps[0];
        var steps = Enumerable.Repeat(step, Plan.MostSteps).ToList();

        Assert.That(new Plan(First, steps).Steps, Has.Count.EqualTo(Plan.MostSteps));
        steps.Add(step);
        Assert.Throws<ToolingException>(() => _ = new Plan(First, steps));
    }
}
