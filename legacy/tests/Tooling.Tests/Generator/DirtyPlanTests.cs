using System.Text.RegularExpressions;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// MG6 R9 to R21: the plan of a bank with dirty data. For the banks with dirty data the plans are gone through in
/// order, keeping each account's steps, and for the chances of the draws a bank of 2,000 customers.
/// </summary>
public sealed partial class DirtyPlanTests
{
    private static readonly DateOnly First = new(2026, 11, 1);

    /// <summary>An account of a plan and its steps, each with the date of its plan.</summary>
    private sealed record Kept(PlannedAccount Account, IReadOnlyList<(DateOnly Date, Step Step)> Steps)
    {
        public string Number => Account.Number.ToString();

        public int DaysAfterOpening(DateOnly date) => date.DayNumber - Account.OpenedOn.DayNumber;
    }

    private static readonly Dictionary<BankInput, IReadOnlyList<Kept>> Gone = [];

    /// <summary>Every account that the first 60 plans of a bank name, in the order in which they are opened, with all of its steps.</summary>
    private static IReadOnlyList<Kept> AccountsOf(BankInput input)
    {
        lock (Gone)
        {
            if (!Gone.TryGetValue(input, out var kept))
            {
                Gone[input] = kept =
                [
                    .. Banks.StepsOf(input).Where(item => item.Step.Account is not null)
                        .GroupBy(item => item.Step.Account!.Number)
                        .Select(account => new Kept(account.First().Step.Account!, [.. account])),
                ];
            }

            return kept;
        }
    }

    private static IEnumerable<Kept> With<T>(BankInput input)
        where T : Fate => AccountsOf(input).Where(kept => kept.Account.Fate is T);

    private static double Percent(int part, int whole) => part * 100.0 / whole;

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void A_bank_without_dirty_data_has_no_dated_step_and_no_account_with_a_fate(BankInput input)
    {
        Assert.That(Banks.StepsOf(input).Where(item => item.Step.Dated is not null), Is.Empty);
        Assert.That(AccountsOf(input).Where(kept => kept.Account.Fate != Fate.None), Is.Empty);
    }

    [Test]
    public void Only_an_ordinary_account_in_use_has_a_fate()
    {
        var with = AccountsOf(Banks.Large).Where(kept => kept.Account.Fate != Fate.None).ToArray();

        Assert.That(with, Is.Not.Empty);
        Assert.That(with.Where(kept => kept.Account.Corporate || !kept.Account.InUse), Is.Empty);
    }

    // ---- R12 ----

    [Test]
    public void Of_2000_customers_of_the_first_date_1_to_3_in_a_hundred_have_a_long_unused_account_and_no_later_customer_has()
    {
        var unused = With<Fate.LongUnused>(Banks.Large).ToArray();

        var could = AccountsOf(Banks.Large).Count(kept => !kept.Account.Corporate && kept.Account.InUse && kept.Account.Number.Suffix == "000" && kept.Account.Customer.OpenedOn == First);
        Assert.That(Percent(unused.Length, could), Is.InRange(1.0, 3.0));
        Assert.That(unused.Select(kept => (kept.Account.Number.Suffix, kept.Account.Customer.OpenedOn)), Has.All.EqualTo(("000", First)));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void A_long_unused_account_its_customer_and_its_one_deposit_are_steps_of_the_first_date_dated_one_day_long_before(BankInput input)
    {
        var unused = With<Fate.LongUnused>(input).ToArray();

        Assert.That(unused, Is.Not.Empty);
        foreach (var kept in unused)
        {
            var day = ((Fate.LongUnused)kept.Account.Fate).Day;
            Assert.That(First.DayNumber - day.DayNumber, Is.InRange(300, 600), kept.Number);
            Assert.That(
                kept.Steps.Select(item => (item.Date, item.Step.Kind, item.Step.Dated)),
                Is.EqualTo(new[] { (First, StepKind.OpenAccount, (DateOnly?)day), (First, StepKind.Deposit, day) }),
                kept.Number);
            Assert.That(kept.Steps[1].Step.Amount!.Minor, Is.InRange(5_000, 500_000));
            var customer = Banks.StepsOf(input).Single(item => item.Step.Kind == StepKind.OpenCustomer && item.Step.Customer!.Number == kept.Account.Customer.Number);
            Assert.That((customer.Date, customer.Step.Dated), Is.EqualTo((First, (DateOnly?)day)), kept.Number);
        }

        var customers = unused.Select(kept => kept.Account.Customer.Number).ToHashSet();
        Assert.That(
            Banks.StepsOf(input).Where(item => item.Step.Kind == StepKind.OpenCustomer && item.Step.Dated is not null).Select(item => item.Step.Customer!.Number),
            Is.EquivalentTo(customers));
    }

    [Test]
    public void Days_on_both_sides_of_330_occur()
    {
        var days = With<Fate.LongUnused>(Banks.Large).Select(kept => First.DayNumber - ((Fate.LongUnused)kept.Account.Fate).Day.DayNumber).ToArray();

        Assert.That(days, Has.Some.LessThan(330).And.Some.GreaterThanOrEqualTo(330));
    }

    // ---- R20 ----

    [GeneratedRegex(@"^GEN-[0-9]{8}-[0-9]{5} (?<step>(open-customer C[0-9]{6} (entity [^ ].*|person [^ ]+ [^ ]+)|open-account 99-0001-[0-9]{7}-[0-9]{3} C[0-9]{6} (SNZD|SUSD|CNZD|CUSD)|(deposit|withdrawal|hold) 99-0001-[0-9]{7}-[0-9]{3} [0-9]+\.[0-9]{2} (NZD|USD)|release 99-0001-[0-9]{7}-[0-9]{3} GEN-[0-9]{8}-[0-9]{5}|close 99-0001-[0-9]{7}-[0-9]{3}))$|^GEN-[0-9]{8}-[0-9]{5} (?<tax>tax-number C[0-9]{6} [^ ].*)$")]
    private static partial Regex LineForm();

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void Every_line_has_a_form_of_R18_or_of_R20_and_a_dated_step_ends_with_its_date(BankInput input)
    {
        foreach (var (_, step) in Banks.StepsOf(input))
        {
            var line = step.Line;
            if (step.Dated is { } dated)
            {
                var ending = $" dated {dated.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}";
                Assert.That(line, Does.EndWith(ending));
                line = line[..^ending.Length];
            }

            Assert.That(line, Does.Match(LineForm()));
            Assert.That(line, Does.StartWith(step.Reference + " "));
        }
    }
}
