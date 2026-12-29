using MyBank.Core.Interest.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE6 R9: the two balances of each day of a run. The figures are those of the second table of "A back-dated posting, by hand".</summary>
public sealed class DayBalancesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly AccountId Account = AccountId.Of(45);

    [Test]
    public void The_days_of_the_example_have_the_balances_of_its_table()
    {
        var sums = new AccountSumsByValueDate(
            Account,
            Sums(0m, 1940.71m),
            [On(11, 10, 808.55m, 1000m), On(11, 22, 0m, 1504.60m), On(11, 25, 305.84m, 0m), On(12, 1, 0m, 5.29m)]);

        var days = DayBalances.OfARun(sums, BackDated(On(11, 10, 0m, 1000m)), Day(11, 10), Day(12, 4));

        Assert.That(days, Is.EqualTo(new[]
        {
            Days(Day(11, 10), 12, 1132.16m, 2132.16m), Days(Day(11, 22), 3, 2636.76m, 3636.76m), Days(Day(11, 25), 6, 2330.92m, 3330.92m), Days(Day(12, 1), 4, 2336.21m, 3336.21m),
        }.SelectMany(its => its)));
    }

    [Test]
    public void Only_the_back_dated_lines_up_to_a_day_are_in_the_difference_of_its_two_balances()
    {
        var sums = new AccountSumsByValueDate(Account, Sums(0m, 100m), [On(11, 12, 0m, 50m), On(11, 16, 30m, 0m)]);

        var days = DayBalances.OfARun(sums, BackDated(On(11, 12, 0m, 50m), On(11, 16, 30m, 0m)), Day(11, 11), Day(11, 17));

        Assert.That(days, Is.EqualTo(new[] { Days(Day(11, 11), 1, 100m, 100m), Days(Day(11, 12), 4, 100m, 150m), Days(Day(11, 16), 2, 100m, 120m) }.SelectMany(its => its)));
    }

    [Test]
    public void A_back_dated_line_from_before_the_first_day_is_in_every_day()
    {
        var sums = new AccountSumsByValueDate(Account, Sums(0m, 100m), []);

        Assert.That(DayBalances.OfARun(sums, BackDated(On(11, 1, 0m, 40m)), Day(11, 5), Day(11, 5)), Is.EqualTo(Days(Day(11, 5), 1, 60m, 100m)));
    }

    [Test]
    public void A_debit_and_a_credit_of_one_amount_and_one_value_date_change_no_balance()
    {
        var sums = new AccountSumsByValueDate(Account, Sums(0m, 100m), [On(11, 12, 50m, 50m)]);

        Assert.That(DayBalances.OfARun(sums, BackDated(On(11, 12, 50m, 50m)), Day(11, 12), Day(11, 14)), Is.EqualTo(Days(Day(11, 12), 3, 100m, 100m)));
    }

    [Test]
    public void A_balance_may_be_below_zero()
    {
        var sums = new AccountSumsByValueDate(Account, Sums(100m, 100m), [On(11, 10, 80m, 0m)]);

        Assert.That(DayBalances.OfARun(sums, BackDated(On(11, 1, 100m, 0m)), Day(11, 10), Day(11, 10)), Is.EqualTo(Days(Day(11, 10), 1, 20m, -80m)));
    }

    [Test]
    public void A_day_is_lower_when_the_lines_up_to_it_take_more_than_they_give()
    {
        Assert.That(DayBalances.AnyIsLower(BackDated(On(11, 10, 0.01m, 0m))), Is.True, "a debit");
        Assert.That(DayBalances.AnyIsLower(BackDated(On(11, 10, 100m, 99.99m))), Is.True, "a debit above a credit of its value date");
        Assert.That(DayBalances.AnyIsLower(BackDated(On(11, 10, 100m, 0m), On(11, 12, 0m, 500m))), Is.True, "the two days before the credit");
        Assert.That(DayBalances.AnyIsLower(BackDated(On(11, 10, 0m, 100m), On(11, 12, 100.01m, 0m))), Is.True, "from the second value date on");
    }

    [Test]
    public void No_day_is_lower_when_the_lines_up_to_each_give_what_they_take_or_more()
    {
        Assert.That(DayBalances.AnyIsLower(BackDated(On(11, 10, 0m, 100m))), Is.False, "a credit");
        Assert.That(DayBalances.AnyIsLower(BackDated(On(11, 10, 100m, 100m))), Is.False, "a credit that was reversed");
        Assert.That(DayBalances.AnyIsLower(BackDated(On(11, 10, 0m, 100m), On(11, 12, 100m, 0m))), Is.False, "a credit from an earlier day than the debit");
    }

    [Test]
    public void Two_accounts_two_currencies_and_a_run_that_ends_before_it_begins_are_mistakes_of_the_caller()
    {
        var sums = new AccountSumsByValueDate(Account, Sums(0m, 100m), []);
        var usd = AccountSums.Of(Money.Of(0m, Currency.FromCode("USD")), Money.Of(1m, Currency.FromCode("USD")));

        Assert.That(() => DayBalances.OfARun(sums, new BackDatedLines(AccountId.Of(46), [On(11, 1, 0m, 1m)]), Day(11, 5), Day(11, 5)), Throws.ArgumentException);
        Assert.That(() => DayBalances.OfARun(sums, BackDated(new ValueDateSums(Day(11, 1), usd)), Day(11, 5), Day(11, 5)), Throws.InvalidOperationException);
        Assert.That(() => DayBalances.OfARun(sums, BackDated(On(11, 1, 0m, 1m)), Day(11, 5), Day(11, 4)), Throws.ArgumentException);
    }

    private static IEnumerable<DayBalances> Days(BusinessDate first, int count, decimal before, decimal after) =>
        Enumerable.Range(0, count).Select(at => new DayBalances(first.AddDays(at), Money.Of(before, Nzd), Money.Of(after, Nzd)));

    private static BackDatedLines BackDated(params ValueDateSums[] lines) => new(Account, lines);

    private static ValueDateSums On(int month, int day, decimal debits, decimal credits) => new(Day(month, day), Sums(debits, credits));

    private static AccountSums Sums(decimal debits, decimal credits) => AccountSums.Of(Money.Of(debits, Nzd), Money.Of(credits, Nzd));

    private static BusinessDate Day(int month, int day) => BusinessDate.Of(2026, month, day);
}
