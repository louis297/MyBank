using System.Text.RegularExpressions;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG3 R10 to R15: the business of a business date. For the banks, the plans are gone through in order, keeping
/// each account's planned balance and hold.
/// </summary>
public sealed partial class BusinessTests
{
    private static readonly Currency Nzd = CurrencyTable.Find("NZD")!;

    private static readonly StepKind[] Transactions = [StepKind.Deposit, StepKind.Withdrawal, StepKind.Hold];

    /// <summary>What a test keeps of one account while it goes through the plans.</summary>
    private sealed class Kept(PlannedAccount account)
    {
        public PlannedAccount Account { get; } = account;

        public long Balance { get; set; }

        public Step? Hold { get; set; }

        public DateOnly HoldDate { get; set; }

        public long Available => Balance - (Hold?.Amount!.Minor ?? 0);

        public List<(DateOnly Date, Step Step)> Steps { get; } = [];
    }

    /// <summary>
    /// Goes through the plans of a bank, checks R11 and R13 at each step, and gives back every account with its
    /// steps.
    /// </summary>
    private static Dictionary<string, Kept> GoThrough(BankInput input)
    {
        var accounts = new Dictionary<string, Kept>();
        foreach (var plan in Banks.PlansOf(input))
        {
            foreach (var step in plan.Steps.Where(step => step.Kind is not (StepKind.OpenCustomer or StepKind.TaxNumber)))
            {
                var number = step.Account!.Number.ToString();
                if (step.Kind == StepKind.OpenAccount)
                {
                    accounts.Add(number, new Kept(step.Account));
                }

                var kept = accounts[number];
                kept.Steps.Add((plan.Date, step));
                switch (step.Kind)
                {
                    case StepKind.Deposit:
                        kept.Balance += step.Amount!.Minor;
                        break;
                    case StepKind.Withdrawal:
                        Assert.That(kept.Available, Is.GreaterThanOrEqualTo(step.Amount!.Minor), step.Reference);
                        kept.Balance -= step.Amount.Minor;
                        break;
                    case StepKind.Hold:
                        Assert.That(kept.Hold, Is.Null, step.Reference);
                        Assert.That(kept.Available, Is.GreaterThanOrEqualTo(step.Amount!.Minor), step.Reference);
                        kept.Hold = step;
                        kept.HoldDate = plan.Date;
                        break;
                    case StepKind.Release:
                        Assert.That(kept.Hold, Is.Not.Null, step.Reference);
                        Assert.That(step.HoldReference, Is.EqualTo(kept.Hold!.Reference));
                        Assert.That(plan.Date.DayNumber - kept.HoldDate.DayNumber, Is.InRange(1, 7), step.Reference);
                        Assert.That(step.Amount, Is.EqualTo(kept.Hold.Amount), step.Reference);
                        kept.Hold = null;
                        break;
                }

                Assert.That(kept.Balance, Is.GreaterThanOrEqualTo(0), step.Reference);
                Assert.That(kept.Available, Is.GreaterThanOrEqualTo(0), step.Reference);
            }

            foreach (var kept in accounts.Values.Where(kept => kept.Hold is not null))
            {
                Assert.That(plan.Date.DayNumber - kept.HoldDate.DayNumber, Is.LessThanOrEqualTo(7), kept.Hold!.Reference);
            }
        }

        return accounts;
    }

    [GeneratedRegex(@"^[0-9]+\.[0-9]{2}$")]
    private static partial Regex TwoPlaces();

    [Test]
    public void An_amount_is_greater_than_zero()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = new PlanAmount(0, Nzd));
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = new PlanAmount(-1, Nzd));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_amount_is_greater_than_zero_and_has_two_decimal_places(BankInput input)
    {
        var amounts = Banks.StepsOf(input).Select(item => item.Step.Amount).OfType<PlanAmount>().ToArray();

        Assert.That(amounts, Is.Not.Empty);
        foreach (var amount in amounts)
        {
            Assert.That(amount.Minor, Is.GreaterThan(0));
            Assert.That(amount.Text, Does.Match(TwoPlaces()));
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_ordinary_account_in_use_has_one_deposit_from_50_to_5000_on_its_opening_date(BankInput input)
    {
        foreach (var kept in GoThrough(input).Values.Where(kept => !kept.Account.Corporate && kept.Account.InUse))
        {
            var first = kept.Steps.Where(item => item.Date == kept.Account.OpenedOn).Select(item => item.Step).ToArray();

            Assert.That(first.Select(step => step.Kind), Is.EqualTo(new[] { StepKind.OpenAccount, StepKind.Deposit }), kept.Account.Number.ToString());
            Assert.That(first[1].Amount!.Minor, Is.InRange(5_000, 500_000));
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_corporate_account_has_250000_and_then_at_most_four_transactions_a_date(BankInput input)
    {
        var counts = new HashSet<int>();
        foreach (var kept in GoThrough(input).Values.Where(kept => kept.Account.Corporate))
        {
            Assert.That(kept.Steps[1].Step.Kind, Is.EqualTo(StepKind.Deposit));
            Assert.That(kept.Steps[1].Step.Amount!.Minor, Is.EqualTo(25_000_000));
            foreach (var date in Banks.PlansOf(input).Select(plan => plan.Date))
            {
                var count = kept.Steps.Skip(2).Count(item => item.Date == date && Transactions.Contains(item.Step.Kind));
                Assert.That(count, Is.InRange(0, 4));
                counts.Add(count);
            }
        }

        Assert.That(counts, Does.Contain(0).And.Contain(4));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void An_ordinary_account_has_at_most_one_transaction_and_one_release_on_a_later_date(BankInput input)
    {
        foreach (var kept in GoThrough(input).Values.Where(kept => !kept.Account.Corporate))
        {
            foreach (var date in kept.Steps.Where(item => item.Date != kept.Account.OpenedOn).GroupBy(item => item.Date))
            {
                Assert.That(date.Count(item => Transactions.Contains(item.Step.Kind)), Is.LessThanOrEqualTo(1));
                Assert.That(date.Count(item => item.Step.Kind == StepKind.Release), Is.LessThanOrEqualTo(1));
            }
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_amount_is_inside_the_range_of_R12_for_its_kind_and_account(BankInput input)
    {
        foreach (var kept in GoThrough(input).Values)
        {
            var corporate = kept.Account.Corporate;
            var firstDeposit = true;
            foreach (var (_, step) in kept.Steps)
            {
                var minor = step.Amount?.Minor ?? 0;
                switch (step.Kind)
                {
                    case StepKind.Deposit when firstDeposit:
                        Assert.That(minor, corporate ? Is.EqualTo(25_000_000) : Is.InRange(5_000, 500_000));
                        firstDeposit = false;
                        break;
                    case StepKind.Deposit:
                        Assert.That(minor, corporate ? Is.InRange(10_000, 5_000_000) : Is.InRange(100, 500_000), step.Reference);
                        break;
                    case StepKind.Withdrawal:
                        Assert.That(minor, corporate ? Is.InRange(1, 5_000_000) : Is.InRange(1, 200_000), step.Reference);
                        break;
                    case StepKind.Hold:
                        Assert.That(minor, corporate ? Is.InRange(100, 1_000_000) : Is.InRange(100, 50_000), step.Reference);
                        break;
                }
            }
        }
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void A_release_stands_before_the_other_steps_of_its_account_on_its_date(BankInput input)
    {
        var releases = 0;
        foreach (var kept in GoThrough(input).Values)
        {
            foreach (var date in kept.Steps.GroupBy(item => item.Date))
            {
                var kinds = date.Select(item => item.Step.Kind).ToArray();
                if (kinds.Contains(StepKind.Release))
                {
                    releases++;
                    Assert.That(Array.IndexOf(kinds, StepKind.Release), Is.EqualTo(0), kept.Account.Number.ToString());
                }
            }
        }

        Assert.That(releases, Is.GreaterThan(0));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void An_unused_account_is_opened_and_closed_7_to_27_dates_later_and_nothing_else(BankInput input)
    {
        var last = Banks.PlansOf(input)[^1].Date;
        var closed = 0;
        foreach (var kept in GoThrough(input).Values)
        {
            var closings = kept.Steps.Where(item => item.Step.Kind == StepKind.Close).ToArray();
            if (kept.Account.InUse)
            {
                Assert.That(closings, Is.Empty, kept.Account.Number.ToString());
                continue;
            }

            var opened = kept.Account.OpenedOn;
            var due = kept.Account.ClosedOn!.Value;
            Assert.That(due.DayNumber - opened.DayNumber, Is.InRange(7, 27));
            var expected = due <= last ? new[] { StepKind.OpenAccount, StepKind.Close } : [StepKind.OpenAccount];
            Assert.That(kept.Steps.Select(item => item.Step.Kind), Is.EqualTo(expected), kept.Account.Number.ToString());
            if (due <= last)
            {
                Assert.That(closings.Single().Date, Is.EqualTo(due));
                closed++;
            }
        }

        Assert.That(closed, Is.GreaterThan(0));
    }

    [TestCaseSource(typeof(Banks), nameof(Banks.Both))]
    public void Every_kind_occurs_on_ordinary_and_on_corporate_accounts_but_a_corporate_closing(BankInput input)
    {
        var accounts = GoThrough(input).Values.ToArray();
        StepKind[] kinds = [StepKind.Deposit, StepKind.Withdrawal, StepKind.Hold, StepKind.Release, StepKind.Close];

        var ordinary = accounts.Where(kept => !kept.Account.Corporate).SelectMany(kept => kept.Steps).Select(item => item.Step.Kind).ToHashSet();
        var corporate = accounts.Where(kept => kept.Account.Corporate).SelectMany(kept => kept.Steps).Select(item => item.Step.Kind).ToHashSet();
        Assert.That(ordinary, Is.SupersetOf(kinds));
        Assert.That(corporate, Is.SupersetOf(kinds.Except([StepKind.Close])));
        Assert.That(corporate, Does.Not.Contain(StepKind.Close));
    }

    [TestCase(0, 0L, false, StepKind.Deposit)]
    [TestCase(4, 0L, false, StepKind.Deposit)]
    [TestCase(5, 1L, false, StepKind.Withdrawal)]
    [TestCase(8, 1L, true, StepKind.Withdrawal)]
    [TestCase(9, 100L, false, StepKind.Hold)]
    [TestCase(5, 0L, false, StepKind.Deposit)]
    [TestCase(8, 0L, true, StepKind.Deposit)]
    [TestCase(9, 100_000L, true, StepKind.Deposit)]
    [TestCase(9, 99L, false, StepKind.Deposit)]
    public void The_kind_of_a_transaction_follows_its_draw_and_the_account(long drawn, long available, bool holdInPlace, StepKind kind)
    {
        Assert.That(Generator.ChooseKind(drawn, available, holdInPlace, Nzd), Is.EqualTo(kind));
    }
}
