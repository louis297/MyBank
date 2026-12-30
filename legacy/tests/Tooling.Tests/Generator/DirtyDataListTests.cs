using System.Globalization;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>MG6 R30: the dirty data list, held against what the test finds by going through the plans itself.</summary>
public sealed class DirtyDataListTests
{
    private static readonly DateOnly First = new(2026, 11, 1);
    private static readonly DateOnly Last = new(2026, 12, 5);

    /// <summary>The words of the kinds, in the order of R30's table.</summary>
    private static readonly string[] Words =
    [
        "rate-changed", "long-unused", "closed-with-interest", "closed-with-balance", "blocked", "never-activated", "undone",
        "back-dated", "same-person", "no-tax-number", "tax-number-fails", "tax-number-spelled", "tax-number-text", "below-zero", "fraction",
    ];

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string[] LinesOf(BankInput input, DateOnly date) => DirtyDataList.Of(input, date).Text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static string[] LinesOf(BankInput input, DateOnly date, string word) =>
        [.. LinesOf(input, date).Where(line => line.Split(' ')[0] == word)];

    /// <summary>The test's own list: what the lines of the plans up to a date say, and nothing of the generator's fates.</summary>
    private static IEnumerable<string> Expected(BankInput input, DateOnly date)
    {
        var steps = Banks.StepsOf(input).Where(item => item.Date <= date).ToList();
        IEnumerable<(DateOnly Date, Step Step)> Of(StepKind kind) => steps.Where(item => item.Step.Kind == kind);
        string Number((DateOnly Date, Step Step) item) => item.Step.Account!.Number.ToString();

        foreach (var change in Of(StepKind.ChangeRate))
        {
            foreach (var opened in Of(StepKind.OpenAccount).Where(item => item.Date < change.Date && item.Step.Account!.Product.ShortName == "SNZD"))
            {
                yield return $"rate-changed {Number(opened)} 3.65";
            }
        }

        foreach (var opened in Of(StepKind.OpenAccount).Where(item => item.Step.Dated is not null))
        {
            yield return $"long-unused {Number(opened)} {Text(opened.Step.Dated!.Value)}";
        }

        var posted = Of(StepKind.PostInterest).Select(Number).ToHashSet();
        foreach (var closed in Of(StepKind.ClosePaid))
        {
            yield return $"{(posted.Contains(Number(closed)) ? "closed-with-balance" : "closed-with-interest")} {Number(closed)} {Text(closed.Date)}";
        }

        foreach (var item in steps)
        {
            var line = item.Step.Line.Split(' ');
            switch (item.Step.Kind)
            {
                case StepKind.Block:
                    yield return $"blocked {line[2]} {line[3]}";
                    break;
                case StepKind.ApplyAccount:
                    yield return $"never-activated {line[2]}";
                    break;
                case StepKind.Undo:
                    yield return $"undone {line[2]} {line[3]}";
                    break;
                case StepKind.Deposit or StepKind.Withdrawal when item.Step.Dated is not null:
                    yield return $"back-dated {line[2]} {line[0]}";
                    break;
            }
        }

        var texts = Of(StepKind.TaxNumber).ToDictionary(item => item.Step.Customer!.Number, item => item.Step.TaxNumber!);
        foreach (var customer in Of(StepKind.OpenCustomer).Select(item => item.Step.Customer!))
        {
            if (customer.SecondNumberOf is { } first)
            {
                yield return $"same-person {customer.Number} {first.Number}";
            }

            if (!texts.TryGetValue(customer.Number, out var text))
            {
                yield return $"no-tax-number {customer.Number}";
            }
            else if (text.StartsWith("applied for ", StringComparison.Ordinal))
            {
                yield return $"tax-number-text {customer.Number}";
            }
            else if (text.Contains('-', StringComparison.Ordinal))
            {
                yield return $"tax-number-spelled {customer.Number}";
            }
            else if (!IrdNumbers.Passes(text))
            {
                yield return $"tax-number-fails {customer.Number}";
            }
        }

        foreach (var state in ImpossibleState.Of(input, date))
        {
            yield return state.Kind == DirtyKind.BelowZero
                ? $"below-zero {state.Account.Number} {state.Value.ToString("0.00", CultureInfo.InvariantCulture)}"
                : $"fraction {state.Account.Number} {state.Value.ToString("0.000", CultureInfo.InvariantCulture)}";
        }
    }

    [TestCase("2026-11-01")]
    [TestCase("2026-12-05")]
    public void The_list_of_the_default_bank_is_empty(string date) =>
        Assert.That(DirtyDataList.Of(BankInput.Default, DateOnly.Parse(date, CultureInfo.InvariantCulture)).Text, Is.Empty);

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void Each_kinds_records_are_those_that_the_plans_make(BankInput input)
    {
        Assert.That(LinesOf(input, Last), Is.EquivalentTo(Expected(input, Last)));
    }

    [Test]
    public void As_at_its_last_business_date_the_migration_bank_has_two_records_of_each_kind_or_more()
    {
        var lines = LinesOf(Banks.Migration, Last).GroupBy(line => line.Split(' ')[0]).ToDictionary(kind => kind.Key, kind => kind.Count());

        Assert.That(lines.Keys, Is.EquivalentTo(Words));
        Assert.That(lines.Values, Has.All.GreaterThanOrEqualTo(2));
    }

    [Test]
    public void The_list_has_no_line_of_a_changed_rate_before_the_change_and_one_for_each_account_opened_before_it_from_then_on()
    {
        var change = new DateOnly(2026, 11, 16);
        var opened = Banks.StepsOf(Banks.Migration).Count(item => item.Step.Kind == StepKind.OpenAccount && item.Date < change && item.Step.Account!.Product.ShortName == "SNZD");

        Assert.That(LinesOf(Banks.Migration, change.AddDays(-1), "rate-changed"), Is.Empty);
        Assert.That(LinesOf(Banks.Migration, change, "rate-changed"), Has.Length.EqualTo(opened));
    }

    [Test]
    public void A_closed_account_has_interest_until_it_is_posted_and_a_balance_from_then_on()
    {
        var (date, step) = Banks.StepsOf(Banks.Migration).First(item => item.Step.Kind == StepKind.PostInterest);
        var number = step.Account!.Number.ToString();

        Assert.That(LinesOf(Banks.Migration, date.AddDays(-1), "closed-with-interest"), Has.Some.Contains(number));
        Assert.That(LinesOf(Banks.Migration, date.AddDays(-1), "closed-with-balance"), Has.None.Contains(number));
        Assert.That(LinesOf(Banks.Migration, date, "closed-with-interest"), Has.None.Contains(number));
        Assert.That(LinesOf(Banks.Migration, date, "closed-with-balance"), Has.Some.Contains(number));
    }

    [Test]
    public void A_second_number_with_a_spelled_tax_number_is_the_same_person_and_spelled()
    {
        var second = Banks.CustomersOf(Banks.Large).First(customer => customer.SecondNumberOf is not null && customer.TaxNumberForm == TaxNumberForm.Spelled);

        Assert.That(LinesOf(Banks.Large, second.OpenedOn), Is.SupersetOf(new[] { $"same-person {second.Number} {second.SecondNumberOf!.Number}", $"tax-number-spelled {second.Number}" }));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void The_kinds_come_in_the_order_of_the_table_and_the_lines_of_a_kind_in_ordinal_order(BankInput input)
    {
        var text = DirtyDataList.Of(input, Last).Text;

        Assert.That(text, Does.EndWith("\n").And.Not.Contain("  "));
        Assert.That(text, Does.Not.Contain(" \n"));
        var lines = LinesOf(input, Last);
        Assert.That(lines.Select(line => Array.IndexOf(Words, line.Split(' ')[0])), Is.Ordered);
        foreach (var kind in lines.GroupBy(line => line.Split(' ')[0]))
        {
            Assert.That(kind, Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal), kind.Key);
        }
    }

    [Test]
    public void The_list_as_at_a_date_before_the_first_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DirtyDataList.Of(Banks.Migration, First.AddDays(-1)));
}
