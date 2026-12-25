using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R22: the balance of a GL account, added up from its posting lines.</summary>
public sealed class GlAccountBalanceTests : PostingFixture
{
    [Test]
    public async Task A_GL_account_with_no_line_has_a_balance_of_zero_in_its_currency()
    {
        await OnTheSharedDatabase();

        Assert.That(Text(await Stands(await Cash())), Is.EqualTo("0.00 NZD - 0.00 NZD: 0.00 NZD"));
        Assert.That(Text(await Stands(await Cash(Jpy))), Is.EqualTo("0 JPY - 0 JPY: 0 JPY"));
    }

    [Test]
    public async Task The_balance_is_the_side_that_raises_it_less_the_other()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        await Posted(Asked(Debit(cash, 100m), Credit(capital, 100m)));
        await Posted(Asked(Debit(capital, 30m), Credit(cash, 30m)));

        Assert.That(Text(await Stands(cash)), Is.EqualTo("100.00 NZD - 30.00 NZD: 70.00 NZD"));
        Assert.That(Text(await Stands(capital)), Is.EqualTo("30.00 NZD - 100.00 NZD: 70.00 NZD"));
        Assert.That(((GlAccountBalanceAnswer.Found)await Stands(cash)).Account, Is.EqualTo(await Chart.Read(cash, CancellationToken.None)));
    }

    [Test]
    public async Task An_expense_is_raised_by_a_debit_and_an_income_account_and_a_liability_by_a_credit()
    {
        await OnTheSharedDatabase();
        var (expense, income, liability) = (await Open(GlAccountType.Expense), await Open(GlAccountType.Income), await Open(GlAccountType.Liability));
        await Posted(Asked(Debit(expense, 100m), Credit(income, 60m), Credit(liability, 40m)));

        Assert.That(Text(await Stands(expense)), Is.EqualTo("100.00 NZD - 0.00 NZD: 100.00 NZD"));
        Assert.That(Text(await Stands(income)), Is.EqualTo("0.00 NZD - 60.00 NZD: 60.00 NZD"));
        Assert.That(Text(await Stands(liability)), Is.EqualTo("0.00 NZD - 40.00 NZD: 40.00 NZD"));
    }

    [Test]
    public async Task A_balance_may_be_below_zero()
    {
        await OnTheSharedDatabase();
        var cash = await Cash();
        await Posted(Asked(Debit(await Capital(), 50m), Credit(cash, 50m)));

        Assert.That(Text(await Stands(cash)), Is.EqualTo("0.00 NZD - 50.00 NZD: -50.00 NZD"));
    }

    [Test]
    public async Task At_the_close_of_a_date_it_is_over_the_postings_that_were_booked_by_then()
    {
        await InFastForward("NZD");
        var (cash, capital) = (await Cash(), await Capital());
        await Posted(Asked(Debit(cash, 100m), Credit(capital, 100m)));
        await Close(First);
        await Posted(Asked(Debit(cash, 40m), Credit(capital, 40m)));

        Assert.That(Text(await Stands(cash)), Is.EqualTo("140.00 NZD - 0.00 NZD: 140.00 NZD"));
        Assert.That(Text(await Stood(First, cash)), Is.EqualTo("100.00 NZD - 0.00 NZD: 100.00 NZD"));
    }

    [Test]
    public async Task At_the_close_of_a_date_before_it_was_opened_a_GL_account_has_figures_of_zero()
    {
        await InFastForward("NZD");
        var cash = await Cash();
        await Close(First);
        var capital = await Capital();
        await Posted(Asked(Debit(cash, 40m), Credit(capital, 40m)));

        Assert.That(Text(await Stood(First, capital)), Is.EqualTo("0.00 NZD - 0.00 NZD: 0.00 NZD"));
        Assert.That(Text(await Stands(capital)), Is.EqualTo("0.00 NZD - 40.00 NZD: 40.00 NZD"));
    }

    [Test]
    public async Task At_the_close_of_a_date_that_has_not_closed_or_that_the_core_has_not_had_there_is_none()
    {
        await InFastForward("NZD");
        var cash = await Cash();
        await Close(First);

        Assert.That(await Stood(First.AddDays(1), cash), Is.EqualTo(new GlAccountBalanceAnswer.NotClosed(First.AddDays(1))));
        Assert.That(await Stood(First.AddDays(-1), cash), Is.EqualTo(new GlAccountBalanceAnswer.UnknownBusinessDate()));
        Assert.That(await Stood(First.AddDays(8), cash), Is.EqualTo(new GlAccountBalanceAnswer.UnknownBusinessDate()));

        await Closing().Start(First.AddDays(1), CancellationToken.None);
        Assert.That(await Stood(First.AddDays(1), cash), Is.EqualTo(new GlAccountBalanceAnswer.NotClosed(First.AddDays(1))), "a date that is closing has not closed");
    }

    [Test]
    public async Task A_number_that_the_chart_does_not_have_has_none()
    {
        await OnTheSharedDatabase();
        var unknown = LedgerFixtures.GlAccountNumber();

        Assert.That(await Stands(unknown), Is.EqualTo(new GlAccountBalanceAnswer.UnknownGlAccount()));
        Assert.That(await Stood(First.AddDays(-1), unknown), Is.EqualTo(new GlAccountBalanceAnswer.UnknownGlAccount()), "the GL account is looked for before the date");
    }

    [Test]
    public async Task In_a_picture_of_its_caller_it_is_of_the_moment_of_the_first_read()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Capital());
        await Posted(Asked(Debit(cash, 2m), Credit(capital, 2m)));

        var (before, after, unknown) = await Transactions().Picture(
            async (picture, token) =>
            {
                var first = await Balances.AsTheBooksStand(picture, cash, token);
                await Posted(Asked(Debit(cash, 1m), Credit(capital, 1m)));
                return (first, await Balances.AsTheBooksStand(picture, cash, token), await Balances.AsTheBooksStand(picture, LedgerFixtures.GlAccountNumber(), token));
            },
            CancellationToken.None);

        Assert.That(Text(before), Is.EqualTo("2.00 NZD - 0.00 NZD: 2.00 NZD"));
        Assert.That(after, Is.EqualTo(before));
        Assert.That(unknown, Is.EqualTo(new GlAccountBalanceAnswer.UnknownGlAccount()));
        Assert.That(Text(await Stands(cash)), Is.EqualTo("3.00 NZD - 0.00 NZD: 3.00 NZD"));
    }

    private Task<GlAccountNumber> Open(GlAccountType type) => Database.OpenGlAccount(type, Nzd, clock: Clock);

    /// <summary>The figures as one text: the debits, the credits, the balance.</summary>
    private static string Text(GlAccountBalanceAnswer answer) => answer is GlAccountBalanceAnswer.Found found
        ? $"{found.Debits.ToLogText()} - {found.Credits.ToLogText()}: {found.Balance.ToLogText()}"
        : $"{answer}";
}
