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

    // ---- R10 ----

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void The_plan_of_the_fifteenth_day_after_the_first_begins_with_the_change_of_the_rate_and_no_other_plan_has_one(BankInput input)
    {
        var changes = Banks.StepsOf(input).Where(item => item.Step.Kind == StepKind.ChangeRate).Select(item => (item.Date, item.Step.Line)).ToArray();

        Assert.That(changes, Is.EqualTo(new[] { (new DateOnly(2026, 11, 16), "GEN-20261116-00001 change-rate SNZD 4.38") }));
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

    // ---- R16, R17 ----

    /// <summary>
    /// The test's own working out of an account: what stands on it by date and by the order of booking, with what was
    /// undone taken away and what is dated counted from its date.
    /// </summary>
    private sealed class Worked
    {
        private readonly List<(DateOnly Date, int Order, string Reference, long Balance, long Hold)> _entries = [];

        public void Add(DateOnly date, Step step)
        {
            var amount = step.Amount?.Minor ?? 0;
            switch (step.Kind)
            {
                case StepKind.Deposit:
                    _entries.Add((step.Dated ?? date, _entries.Count, step.Reference, amount, 0));
                    break;
                case StepKind.Withdrawal:
                    _entries.Add((step.Dated ?? date, _entries.Count, step.Reference, -amount, 0));
                    break;
                case StepKind.Hold:
                    _entries.Add((date, _entries.Count, step.Reference, 0, amount));
                    break;
                case StepKind.Release:
                    _entries.Add((date, _entries.Count, step.Reference, 0, -amount));
                    break;
                case StepKind.Undo:
                    Remove(step.Undoes!.Reference);
                    break;
            }
        }

        public void Remove(string reference) => _entries[_entries.FindIndex(entry => entry.Reference == reference)] = default;

        /// <summary>The balance and the available after each entry that counts, in the order of their dates.</summary>
        public IEnumerable<(DateOnly Date, long Balance, long Available)> Standing()
        {
            var balance = 0L;
            var hold = 0L;
            foreach (var entry in _entries.Where(entry => entry.Reference is not null).OrderBy(entry => entry.Date).ThenBy(entry => entry.Order))
            {
                balance += entry.Balance;
                hold += entry.Hold;
                yield return (entry.Date, balance, balance - hold);
            }
        }
    }

    [Test]
    public void In_a_bank_of_2000_customers_3_to_6_in_a_hundred_accounts_in_use_have_the_fate_undone_and_as_many_back_dated()
    {
        var could = AccountsOf(Banks.Large).Count(kept => !kept.Account.Corporate && kept.Account.InUse);

        Assert.That(Percent(With<Fate.Undone>(Banks.Large).Count(), could), Is.InRange(3.0, 6.0));
        Assert.That(Percent(With<Fate.BackDated>(Banks.Large).Count(), could), Is.InRange(3.0, 6.0));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void An_undo_names_the_latest_transaction_of_its_account_two_days_or_more_before_that_can_be_undone(BankInput input)
    {
        var undos = 0;
        foreach (var kept in AccountsOf(input).Where(kept => kept.Steps.Any(item => item.Step.Kind == StepKind.Undo)))
        {
            var (date, undo) = kept.Steps.Single(item => item.Step.Kind == StepKind.Undo);
            Assert.That(kept.Account.Fate, Is.EqualTo(new Fate.Undone(date)), kept.Number);
            Assert.That(kept.DaysAfterOpening(date), Is.InRange(8, 25), kept.Number);

            var before = kept.Steps.TakeWhile(item => item.Step != undo).ToList();
            Assert.That(before.Select(item => item.Step), Does.Contain(undo.Undoes));
            Assert.That(undo.Amount, Is.EqualTo(undo.Undoes!.Amount));
            var latest = before
                .Where(item => item.Step.Kind is StepKind.Deposit or StepKind.Withdrawal && date.DayNumber - item.Date.DayNumber >= 2)
                .Last(item =>
                {
                    var worked = new Worked();
                    before.ForEach(earlier => worked.Add(earlier.Date, earlier.Step));
                    worked.Remove(item.Step.Reference);
                    return item.Step.Kind == StepKind.Withdrawal || worked.Standing().All(standing => standing.Available >= 0);
                });
            Assert.That(undo.Undoes, Is.EqualTo(latest.Step), kept.Number);
            undos++;
        }

        Assert.That(undos, Is.GreaterThan(0));
        var due = With<Fate.Undone>(input).Where(kept => ((Fate.Undone)kept.Account.Fate).On <= Banks.PlansOf(input)[^1].Date && kept.Steps.All(item => item.Step.Kind != StepKind.Undo));
        Assert.That(
            due.Where(kept => kept.Steps.Any(item => item.Step.Kind == StepKind.Withdrawal && ((Fate.Undone)kept.Account.Fate).On.DayNumber - item.Date.DayNumber >= 2)),
            Is.Empty,
            "a withdrawal can always be undone");
    }

    [Test]
    public void Undone_deposits_and_undone_withdrawals_both_occur()
    {
        var kinds = Banks.StepsOf(Banks.Large).Where(item => item.Step.Kind == StepKind.Undo).Select(item => item.Step.Undoes!.Kind).Distinct();

        Assert.That(kinds, Is.EquivalentTo(new[] { StepKind.Deposit, StepKind.Withdrawal }));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void A_back_dated_transaction_is_dated_from_the_opening_to_the_day_before_and_a_withdrawal_is_covered_at_every_step_since(BankInput input)
    {
        var last = Banks.PlansOf(input)[^1].Date;
        var occurred = 0;
        foreach (var kept in With<Fate.BackDated>(input))
        {
            var fate = (Fate.BackDated)kept.Account.Fate;
            Assert.That(kept.DaysAfterOpening(fate.On), Is.InRange(8, 25), kept.Number);
            Assert.That(fate.Day, Is.InRange(kept.Account.OpenedOn, fate.On.AddDays(-1)), kept.Number);
            if (fate.On > last)
            {
                continue;
            }

            var (date, step) = kept.Steps.Single(item => item.Step.Dated is not null);
            Assert.That((date, step.Dated), Is.EqualTo((fate.On, (DateOnly?)fate.Day)), kept.Number);
            Assert.That(step.Kind, Is.EqualTo(StepKind.Deposit).Or.EqualTo(StepKind.Withdrawal), kept.Number);
            Assert.That(step.Amount!.Minor, step.Kind == StepKind.Deposit ? Is.InRange(100, 500_000) : Is.InRange(1, 200_000), kept.Number);
            if (step.Kind == StepKind.Withdrawal)
            {
                var worked = new Worked();
                kept.Steps.TakeWhile(item => item.Step != step).ToList().ForEach(item => worked.Add(item.Date, item.Step));
                Assert.That(worked.Standing().Where(standing => standing.Date >= step.Dated).Select(standing => standing.Available), Has.All.GreaterThanOrEqualTo(step.Amount.Minor), kept.Number);
                Assert.That(worked.Standing().Last(standing => standing.Date <= step.Dated).Available, Is.GreaterThanOrEqualTo(step.Amount.Minor), kept.Number);
            }

            occurred++;
        }

        Assert.That(occurred, Is.GreaterThan(0));
    }

    [Test]
    public void Back_dated_deposits_and_withdrawals_both_occur_and_so_does_one_dated_before_the_first_of_a_month_and_booked_after_it()
    {
        var dated = With<Fate.BackDated>(Banks.Large).SelectMany(kept => kept.Steps).Where(item => item.Step.Dated is not null).ToArray();

        Assert.That(dated.Select(item => item.Step.Kind).Distinct(), Is.EquivalentTo(new[] { StepKind.Deposit, StepKind.Withdrawal }));
        Assert.That(dated.Where(item => item.Step.Dated!.Value.Month != item.Date.Month && item.Date.Day > 1), Is.Not.Empty);
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void No_planned_balance_and_no_planned_available_is_below_zero_at_any_step(BankInput input)
    {
        foreach (var kept in AccountsOf(input))
        {
            var worked = new Worked();
            var rewritten = false;
            foreach (var (date, step) in kept.Steps)
            {
                worked.Add(date, step);
                rewritten |= step.Kind == StepKind.Undo || step.Dated is not null;
                if (!kept.Account.Corporate && rewritten)
                {
                    Assert.That(worked.Standing().Where(standing => standing.Balance < 0 || standing.Available < 0), Is.Empty, step.Reference);
                }
            }

            Assert.That(worked.Standing().Where(standing => standing.Balance < 0 || standing.Available < 0), Is.Empty, kept.Number);
        }
    }

    // ---- R18 ----

    private static IEnumerable<PlannedCustomer> Ordinary(BankInput input) => Banks.CustomersOf(input).Where(customer => customer.Kind == CustomerKind.Person);

    /// <summary>The text of the step that gives a customer its tax number, for each customer that has such a step.</summary>
    private static Dictionary<string, string> TaxNumbersOf(BankInput input) =>
        Banks.StepsOf(input).Where(item => item.Step.Kind == StepKind.TaxNumber).ToDictionary(item => item.Step.Customer!.Number, item => item.Step.TaxNumber!);

    [Test]
    public void Of_the_ordinary_customers_after_the_first_date_8_to_17_in_a_hundred_are_second_numbers_and_none_of_the_first_date_is()
    {
        var later = Ordinary(Banks.Large).Where(customer => customer.OpenedOn > First).ToArray();

        Assert.That(Percent(later.Count(customer => customer.SecondNumberOf is not null), later.Length), Is.InRange(8.0, 17.0));
        Assert.That(Banks.CustomersOf(Banks.Large).Where(customer => customer.OpenedOn == First && customer.SecondNumberOf is not null), Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void A_second_number_has_the_names_of_a_lower_number_with_its_tax_number_in_the_other_spelling_or_the_names_in_capitals_and_none(bool large)
    {
        var input = large ? Banks.Large : Banks.Migration;
        var customers = Banks.CustomersOf(input).ToDictionary(customer => customer.Number);
        var texts = TaxNumbersOf(input);
        var spelled = new HashSet<string>();
        var forced = 0;
        foreach (var second in customers.Values.Where(customer => customer.SecondNumberOf is not null))
        {
            var first = customers[second.SecondNumberOf!.Number];
            Assert.That(first.Ordinal, Is.LessThan(second.Ordinal), second.Number);
            Assert.That((first.Kind, first.SecondNumberOf), Is.EqualTo((CustomerKind.Person, (PlannedCustomer?)null)), second.Number);
            if (texts.TryGetValue(second.Number, out var text))
            {
                Assert.That((second.GivenName, second.FamilyName), Is.EqualTo((first.GivenName, first.FamilyName)), second.Number);
                Assert.That(text, Is.Not.EqualTo(texts[first.Number]), second.Number);
                Assert.That(text.Replace("-", "", StringComparison.Ordinal), Is.EqualTo(texts[first.Number].Replace("-", "", StringComparison.Ordinal)), second.Number);
                Assert.That(IrdNumbers.Passes(text.Replace("-", "", StringComparison.Ordinal)), Is.True, second.Number);
                Assert.That(spelled.Add(first.Number), Is.True, "Fineract takes no key twice");
            }
            else
            {
                Assert.That((second.GivenName, second.FamilyName), Is.EqualTo((first.GivenName!.ToUpperInvariant(), first.FamilyName!.ToUpperInvariant())), second.Number);
                forced += spelled.Contains(first.Number) ? 1 : 0;
            }
        }

        var seconds = customers.Values.Where(customer => customer.SecondNumberOf is not null).ToArray();
        Assert.That(seconds.Select(second => texts.ContainsKey(second.Number)).Distinct(), Is.EquivalentTo(new[] { true, false }));
        Assert.That(forced, large ? Is.GreaterThan(0) : Is.GreaterThanOrEqualTo(0), "a later second number of a person whose other spelling is taken");
    }

    // ---- R19 ----

    [Test]
    public void Of_the_ordinary_customers_that_are_no_second_number_the_chances_of_R19_hold()
    {
        var customers = Ordinary(Banks.Large).Where(customer => customer.SecondNumberOf is null).ToArray();
        var texts = TaxNumbersOf(Banks.Large);
        var held = customers.Select(customer => texts.GetValueOrDefault(customer.Number)).ToArray();

        Assert.That(Percent(held.Count(text => text is null), customers.Length), Is.InRange(3.0, 7.0));
        Assert.That(Percent(held.Count(text => text is not null && text.All(char.IsAsciiDigit) && !IrdNumbers.Passes(text)), customers.Length), Is.InRange(1.5, 5.0));
        Assert.That(Percent(held.Count(text => text?.Contains('-', StringComparison.Ordinal) == true), customers.Length), Is.InRange(5.0, 11.0));
        Assert.That(Percent(held.Count(text => text?.StartsWith("applied for ", StringComparison.Ordinal) == true), customers.Length), Is.InRange(1.0, 3.5));
    }

    [GeneratedRegex("^[0-9]{2,3}-[0-9]{3}-[0-9]{3}$")]
    private static partial Regex Hyphens();

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void What_a_customer_holds_of_its_tax_number_is_the_number_of_R7_that_number_spelled_or_failing_or_a_text_with_its_customer_number(BankInput input)
    {
        var texts = TaxNumbersOf(input);

        foreach (var customer in Banks.CustomersOf(input))
        {
            var text = texts.GetValueOrDefault(customer.Number);
            var number = customer.TaxNumber?.Text;
            switch (customer.TaxNumberForm)
            {
                case TaxNumberForm.Digits:
                    Assert.That(text, Is.EqualTo(number), customer.Number);
                    Assert.That(IrdNumbers.Passes(text!), Is.True, customer.Number);
                    break;
                case TaxNumberForm.Spelled:
                    Assert.That(text, Does.Match(Hyphens()), customer.Number);
                    Assert.That(text!.Replace("-", "", StringComparison.Ordinal), Is.EqualTo(number), customer.Number);
                    Assert.That(IrdNumbers.Passes(number!), Is.True, customer.Number);
                    break;
                case TaxNumberForm.Fails:
                    Assert.That(IrdNumbers.Passes(text!), Is.False, customer.Number);
                    Assert.That((text![..^1], text[^1]), Is.EqualTo((number![..^1], number[^1] == '9' ? '0' : (char)(number[^1] + 1))), customer.Number);
                    break;
                case TaxNumberForm.Text:
                    Assert.That(text, Is.EqualTo($"applied for {customer.Number}"));
                    break;
                default:
                    Assert.That(text, Is.Null, customer.Number);
                    break;
            }
        }

        Assert.That(texts.Values, Is.Unique);
        Assert.That(Banks.CustomersOf(input).Take(3).Select(customer => customer.TaxNumberForm), Has.All.EqualTo(TaxNumberForm.Digits));
        Assert.That(Banks.CustomersOf(input).Select(customer => customer.TaxNumberForm).Distinct().Count(), Is.EqualTo(5));
    }

    // ---- R20 ----

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void The_change_of_the_rate_comes_first_then_the_customers_then_the_accounts_in_order_and_last_the_tax_numbers(BankInput input)
    {
        static int Place(Step step) => step.Kind switch { StepKind.ChangeRate => 0, StepKind.OpenCustomer => 1, StepKind.TaxNumber => 3, _ => 2 };

        foreach (var plan in Banks.PlansOf(input))
        {
            Assert.That(plan.Steps.Select(Place), Is.Ordered, plan.Date.ToString());
            Assert.That(plan.Steps.Where(step => Place(step) is 1 or 3).Select(step => Place(step) + step.Customer!.Number), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal), plan.Date.ToString());
            Assert.That(plan.Steps.Where(step => Place(step) == 2).Select(step => step.Account!.Number.ToString()), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal), plan.Date.ToString());
            Assert.That(plan.Text, Is.EqualTo(string.Concat(plan.Steps.Select(step => step.Line + "\n"))));
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Dirty))]
    public void A_block_a_closing_an_undo_and_a_back_dated_transaction_are_the_last_step_of_their_account_on_their_date_and_a_posting_of_interest_is_its_only_one(BankInput input)
    {
        foreach (var kept in AccountsOf(input))
        {
            foreach (var date in kept.Steps.GroupBy(item => item.Date))
            {
                var kinds = date.Select(item => item.Step.Kind).ToList();
                Assert.That(kinds.FindIndex(kind => kind is StepKind.Block or StepKind.ClosePaid or StepKind.Close), Is.EqualTo(-1).Or.EqualTo(kinds.Count - 1), kept.Number);
                var rewrites = date.Select(item => item.Step.Kind == StepKind.Undo || (item.Step.Dated is not null && kept.Account.Fate is Fate.BackDated)).ToList();
                Assert.That(rewrites.IndexOf(true), Is.EqualTo(-1).Or.EqualTo(kinds.Count - 1), kept.Number);
                Assert.That(kinds.Contains(StepKind.PostInterest) ? kinds.Count : 1, Is.EqualTo(1), kept.Number);
            }
        }
    }

    [GeneratedRegex(@"^GEN-[0-9]{8}-[0-9]{5} (?<step>(open-customer C[0-9]{6} (entity [^ ].*|person [^ ]+ [^ ]+)|open-account 99-0001-[0-9]{7}-[0-9]{3} C[0-9]{6} (SNZD|SUSD|CNZD|CUSD)|(deposit|withdrawal|hold) 99-0001-[0-9]{7}-[0-9]{3} [0-9]+\.[0-9]{2} (NZD|USD)|release 99-0001-[0-9]{7}-[0-9]{3} GEN-[0-9]{8}-[0-9]{5}|(close|close-paid|post-interest) 99-0001-[0-9]{7}-[0-9]{3}|block 99-0001-[0-9]{7}-[0-9]{3} (all|debits|credits)|change-rate SNZD 4\.38|undo 99-0001-[0-9]{7}-[0-9]{3} GEN-[0-9]{8}-[0-9]{5}|apply-account 99-0001-[0-9]{7}-[0-9]{3} C[0-9]{6} (SNZD|SUSD)))$|^GEN-[0-9]{8}-[0-9]{5} (?<tax>tax-number C[0-9]{6} [^ ].*)$")]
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

    // ---- R21 ----

    /// <summary>
    /// R21: the SHA-256 of the texts of the migration bank's first 60 plans, one after the other. A change that moves it
    /// changes that baseline, and is made on purpose, in the commit that changes it here.
    /// </summary>
    private const string SameBank = "5695d35642d269d966060b46076aae37c9ae5283f8d314f016e158a6dd0a47c4";

    [Test]
    public void The_SHA_256_of_the_texts_of_the_migration_banks_first_60_plans_is_the_figure_this_test_holds()
    {
        var texts = System.Text.Encoding.UTF8.GetBytes(string.Concat(Banks.PlansOf(Banks.Migration).Select(plan => plan.Text)));

        Assert.That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(texts)), Is.EqualTo(SameBank));
    }

    [Test]
    public void The_plan_of_the_30th_business_date_of_the_migration_bank_made_alone_is_the_30th_of_the_plans_made_one_after_the_other()
    {
        var alone = Generator.PlanOf(Banks.Migration, First.AddDays(29));

        Assert.That(alone.Text, Is.Not.Empty.And.EqualTo(Banks.PlansOf(Banks.Migration)[29].Text));
    }

    [Test]
    public void The_line_of_each_kind_that_dirty_data_adds_begins_with_its_word()
    {
        var words = Banks.StepsOf(Banks.Migration).GroupBy(item => item.Step.Kind).ToDictionary(kind => kind.Key, kind => kind.Select(item => item.Step.Line.Split(' ')[1]).Distinct().ToArray());

        Assert.That(words.GetValueOrDefault(StepKind.ApplyAccount), Is.EqualTo(new[] { "apply-account" }));
        Assert.That(words.GetValueOrDefault(StepKind.Block), Is.EqualTo(new[] { "block" }));
        Assert.That(words.GetValueOrDefault(StepKind.ClosePaid), Is.EqualTo(new[] { "close-paid" }));
        Assert.That(words.GetValueOrDefault(StepKind.PostInterest), Is.EqualTo(new[] { "post-interest" }));
        Assert.That(words.GetValueOrDefault(StepKind.Undo), Is.EqualTo(new[] { "undo" }));
    }
}
