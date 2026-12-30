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
        StepKind[] clean = [StepKind.OpenCustomer, StepKind.OpenAccount, StepKind.Deposit, StepKind.Withdrawal, StepKind.Hold, StepKind.Release, StepKind.Close, StepKind.TaxNumber];
        Assert.That(Banks.StepsOf(input).Select(item => item.Step.Kind).Distinct(), Is.SubsetOf(clean));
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

    // ---- R13 ----

    [Test]
    public void In_a_bank_of_2000_customers_2_to_5_in_a_hundred_accounts_in_use_are_closed_as_many_blocked_and_half_to_2_never_activated()
    {
        var could = AccountsOf(Banks.Large).Count(kept => !kept.Account.Corporate && kept.Account.InUse);

        Assert.That(Percent(With<Fate.Closed>(Banks.Large).Count(), could), Is.InRange(2.0, 5.0));
        Assert.That(Percent(With<Fate.Blocked>(Banks.Large).Count(), could), Is.InRange(2.0, 5.0));
        Assert.That(Percent(With<Fate.NeverActivated>(Banks.Large).Count(), could), Is.InRange(0.5, 2.0));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void A_closed_account_has_no_hold_is_paid_out_5_to_20_dates_after_its_opening_and_then_has_its_interest_posted_or_no_step(BankInput input)
    {
        var last = Banks.PlansOf(input)[^1].Date;
        var with = new List<bool>();
        foreach (var kept in With<Fate.Closed>(input))
        {
            var fate = (Fate.Closed)kept.Account.Fate;
            Assert.That(kept.DaysAfterOpening(fate.On), Is.InRange(5, 20), kept.Number);
            Assert.That(kept.Steps.Select(item => item.Step.Kind), Has.None.EqualTo(StepKind.Hold), kept.Number);
            Assert.That(fate.InterestOn, Is.Null.Or.EqualTo(new DateOnly(fate.On.Year, fate.On.Month, 1).AddMonths(1)), kept.Number);
            if (fate.On > last)
            {
                continue;
            }

            var closing = kept.Steps.Single(item => item.Step.Kind == StepKind.ClosePaid);
            Assert.That(closing.Date, Is.EqualTo(fate.On), kept.Number);
            var after = kept.Steps.SkipWhile(item => item != closing).Skip(1).Select(item => (item.Date, item.Step.Kind));
            Assert.That(after, Is.EqualTo(fate.InterestOn is { } on && on <= last ? [(on, StepKind.PostInterest)] : Array.Empty<(DateOnly, StepKind)>()), kept.Number);
            with.Add(fate.InterestOn is not null);
        }

        Assert.That(with, Does.Contain(true).And.Contain(false));
        Assert.That(Banks.StepsOf(input).Where(item => item.Step.Kind == StepKind.PostInterest), Is.Not.Empty);
    }

    // ---- R14 ----

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void A_blocked_account_is_blocked_3_to_20_dates_after_its_opening_and_has_no_step_after(BankInput input)
    {
        var last = Banks.PlansOf(input)[^1].Date;
        var blocked = 0;
        foreach (var kept in With<Fate.Blocked>(input))
        {
            var fate = (Fate.Blocked)kept.Account.Fate;
            Assert.That(kept.DaysAfterOpening(fate.On), Is.InRange(3, 20), kept.Number);
            if (fate.On > last)
            {
                continue;
            }

            Assert.That(kept.Steps.Count(item => item.Step.Kind == StepKind.Block), Is.EqualTo(1), kept.Number);
            var (date, step) = kept.Steps[^1];
            Assert.That((date, step.Kind, step.Block), Is.EqualTo((fate.On, StepKind.Block, fate.Block)), kept.Number);
            blocked++;
        }

        Assert.That(blocked, Is.GreaterThan(0));
    }

    [Test]
    public void The_three_words_of_a_block_occur_and_so_does_a_hold_that_is_in_place_at_the_block_and_never_released()
    {
        var blocked = With<Fate.Blocked>(Banks.Large).ToArray();

        Assert.That(blocked.Select(kept => ((Fate.Blocked)kept.Account.Fate).Block).Distinct(), Is.EquivalentTo(AccountBlock.Three));
        var released = blocked.SelectMany(kept => kept.Steps).Where(item => item.Step.Kind == StepKind.Release).Select(item => item.Step.HoldReference).ToHashSet();
        var ended = blocked.Where(kept => kept.Steps[^1].Step.Kind == StepKind.Block);
        Assert.That(ended.SelectMany(kept => kept.Steps).Where(item => item.Step.Kind == StepKind.Hold && !released.Contains(item.Step.Reference)), Is.Not.Empty);
    }

    // ---- R15 ----

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void An_account_that_is_never_activated_has_one_step_that_applies_for_it_on_the_date_of_its_opening(BankInput input)
    {
        var never = With<Fate.NeverActivated>(input).ToArray();

        Assert.That(never, Is.Not.Empty);
        foreach (var kept in never)
        {
            Assert.That(kept.Steps.Select(item => (item.Date, item.Step.Kind)), Is.EqualTo(new[] { (kept.Account.OpenedOn, StepKind.ApplyAccount) }), kept.Number);
        }

        Assert.That(Banks.StepsOf(input).Count(item => item.Step.Kind == StepKind.ApplyAccount), Is.EqualTo(never.Length));
    }

    // ---- R20 ----

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void A_block_and_a_closing_are_the_last_step_of_their_account_on_their_date_and_a_posting_of_interest_is_its_only_one(BankInput input)
    {
        foreach (var kept in AccountsOf(input))
        {
            foreach (var date in kept.Steps.GroupBy(item => item.Date))
            {
                var kinds = date.Select(item => item.Step.Kind).ToList();
                Assert.That(kinds.FindIndex(kind => kind is StepKind.Block or StepKind.ClosePaid or StepKind.Close), Is.EqualTo(-1).Or.EqualTo(kinds.Count - 1), kept.Number);
                Assert.That(kinds.Contains(StepKind.PostInterest) ? kinds.Count : 1, Is.EqualTo(1), kept.Number);
            }
        }
    }

    [GeneratedRegex(@"^GEN-[0-9]{8}-[0-9]{5} (?<step>(open-customer C[0-9]{6} (entity [^ ].*|person [^ ]+ [^ ]+)|open-account 99-0001-[0-9]{7}-[0-9]{3} C[0-9]{6} (SNZD|SUSD|CNZD|CUSD)|(deposit|withdrawal|hold) 99-0001-[0-9]{7}-[0-9]{3} [0-9]+\.[0-9]{2} (NZD|USD)|release 99-0001-[0-9]{7}-[0-9]{3} GEN-[0-9]{8}-[0-9]{5}|(close|close-paid|post-interest) 99-0001-[0-9]{7}-[0-9]{3}|block 99-0001-[0-9]{7}-[0-9]{3} (all|debits|credits)|apply-account 99-0001-[0-9]{7}-[0-9]{3} C[0-9]{6} (SNZD|SUSD)))$|^GEN-[0-9]{8}-[0-9]{5} (?<tax>tax-number C[0-9]{6} [^ ].*)$")]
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

    [Test]
    public void The_line_of_each_kind_that_dirty_data_adds_begins_with_its_word()
    {
        var words = Banks.StepsOf(Banks.Migration).GroupBy(item => item.Step.Kind).ToDictionary(kind => kind.Key, kind => kind.Select(item => item.Step.Line.Split(' ')[1]).Distinct().ToArray());

        Assert.That(words.GetValueOrDefault(StepKind.ApplyAccount), Is.EqualTo(new[] { "apply-account" }));
        Assert.That(words.GetValueOrDefault(StepKind.Block), Is.EqualTo(new[] { "block" }));
        Assert.That(words.GetValueOrDefault(StepKind.ClosePaid), Is.EqualTo(new[] { "close-paid" }));
        Assert.That(words.GetValueOrDefault(StepKind.PostInterest), Is.EqualTo(new[] { "post-interest" }));
    }
}
