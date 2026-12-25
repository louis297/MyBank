using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.TrialBalanceText;

namespace MyBank.Core.Ledger.Tests;

/// <summary>
/// CL6 R4 and R5: the trial balance, as the books stand and as they stood at a close, added up from the posting lines. It is of a whole database, so each test has one of its own, with a chart that
/// has numbers in an order. The accounts are of the test's own making.
/// </summary>
public sealed class TrialBalanceTests : PostingFixture
{
    private static readonly GlAccountNumber Cash1 = GlAccountNumber.Of("1010-NZD");
    private static readonly GlAccountNumber Deposits1 = GlAccountNumber.Of("2010-NZD");
    private static readonly GlAccountNumber Capital1 = GlAccountNumber.Of("3010-NZD");

    private TrialBalanceReading TrialBalances(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout));

    private Task<TrialBalance> Stands(TimeSpan? lockTimeout = null) => TrialBalances(lockTimeout).AsTheBooksStand(CancellationToken.None);

    private async Task Open(GlAccountNumber number, GlAccountType type, Currency? currency = null, bool hasSubledger = false) =>
        Assert.That(
            await Opening().Open(number, new GlAccountContent(GlAccountName.Of($"{type} of the test"), type, currency ?? Nzd, hasSubledger), AskedBy.Of("local"), CancellationToken.None),
            Is.InstanceOf<OpenGlAccountOutcome.Opened>());

    /// <summary>A core in fast-forward with cash, deposits and capital in NZD.</summary>
    private async Task AChart()
    {
        await InFastForwardWithMadeUpAccounts();
        await Open(Capital1, GlAccountType.Equity);
        await Open(Deposits1, GlAccountType.Liability, hasSubledger: true);
        await Open(Cash1, GlAccountType.Asset);
    }

    /// <summary>A core in fast-forward with cash and capital in NZD and in USD.</summary>
    private async Task<(GlAccountNumber CashUsd, GlAccountNumber CapitalUsd)> AChartInTwoCurrencies()
    {
        await InFastForward("USD", "NZD");
        await Open(Cash1, GlAccountType.Asset);
        await Open(Capital1, GlAccountType.Equity);
        var (cash, capital) = (GlAccountNumber.Of("1010-USD"), GlAccountNumber.Of("3010-USD"));
        await Open(cash, GlAccountType.Asset, Usd);
        await Open(capital, GlAccountType.Equity, Usd);
        return (cash, capital);
    }

    /// <summary>1,000.00 is paid in, an account is credited with 300.00 from cash, and it is debited with 50.00 against cash.</summary>
    private async Task ThreePostings()
    {
        await Posted(Asked(Debit(Cash1, 1000m), Credit(Capital1, 1000m)));
        await Posted(Asked(Debit(Cash1, 300m), CreditOf(Deposits1, 300m, 7001, 1)));
        await Posted(Asked(PostingLine.Of(Deposits1, Side.Debit, Money.Of(50m, Nzd), AccountId.Of(7001), LineNumber.Of(2)), Credit(Cash1, 50m)));
    }

    [Test]
    public async Task A_chart_that_no_posting_names_has_figures_of_zero()
    {
        await AChart();

        var balance = await Stands();

        Assert.That(Text(balance), Is.EqualTo(new[]
        {
            "NZD: 0.00 = 0.00, 0.00 = 0.00", "1010-NZD: 0.00 - 0.00 = 0.00 debit", "2010-NZD: 0.00 - 0.00 = 0.00 credit", "3010-NZD: 0.00 - 0.00 = 0.00 credit",
        }));
        Assert.That(balance.Currencies[0].Rows.Select(row => (row.Content.Name.Value, row.Content.Type, row.Content.HasSubledger)), Is.EqualTo(new[]
        {
            ("Asset of the test", GlAccountType.Asset, false), ("Liability of the test", GlAccountType.Liability, true), ("Equity of the test", GlAccountType.Equity, false),
        }));
        Assert.That(balance.IsBalanced, Is.True);
    }

    [Test]
    public async Task Each_GL_account_has_its_figures_and_the_totals_are_those_of_all()
    {
        await AChart();
        await ThreePostings();

        var balance = await Stands();

        Assert.That(Text(balance), Is.EqualTo(new[]
        {
            "NZD: 1350.00 = 1350.00, 1250.00 = 1250.00", "1010-NZD: 1300.00 - 50.00 = 1250.00 debit", "2010-NZD: 50.00 - 300.00 = 250.00 credit",
            "3010-NZD: 0.00 - 1000.00 = 1000.00 credit",
        }));
        foreach (var row in balance.Currencies.Single().Rows)
        {
            var its = (GlAccountBalanceAnswer.Found)await Stands(row.Number);
            Assert.That((row.Content, row.Debits, row.Credits, row.Balance), Is.EqualTo((its.Account.Content, its.Debits, its.Credits, its.Balance)), $"{row.Number}");
        }
    }

    [Test]
    public async Task An_expense_stands_on_the_debit_side_and_an_income_account_on_the_credit_side()
    {
        await AChart();
        await ThreePostings();
        var (income, expense) = (GlAccountNumber.Of("4010-NZD"), GlAccountNumber.Of("5010-NZD"));
        await Open(income, GlAccountType.Income);
        await Open(expense, GlAccountType.Expense);

        await Posted(Asked(Debit(expense, 10m), Credit(Cash1, 10m)));
        await Posted(Asked(Debit(Cash1, 5m), Credit(income, 5m)));

        var lines = Text(await Stands());
        Assert.That(lines[0], Is.EqualTo("NZD: 1365.00 = 1365.00, 1255.00 = 1255.00"));
        Assert.That(lines.Skip(4), Is.EqualTo(new[] { "4010-NZD: 0.00 - 5.00 = 5.00 credit", "5010-NZD: 10.00 - 0.00 = 10.00 debit" }));
    }

    [Test]
    public async Task A_balance_below_zero_stands_on_its_own_side()
    {
        await AChart();
        await Posted(Asked(Debit(Capital1, 40m), Credit(Cash1, 40m)));

        Assert.That(Text(await Stands()), Is.EqualTo(new[]
        {
            "NZD: 40.00 = 40.00, -40.00 = -40.00", "1010-NZD: 0.00 - 40.00 = -40.00 debit", "2010-NZD: 0.00 - 0.00 = 0.00 credit", "3010-NZD: 40.00 - 0.00 = -40.00 credit",
        }));
    }

    [Test]
    public async Task Each_currency_has_totals_of_its_own()
    {
        var (cashUsd, capitalUsd) = await AChartInTwoCurrencies();
        await Posted(Asked(Debit(Cash1, 1000m), Credit(Capital1, 1000m)));
        await Posted(Asked(Debit(cashUsd, 200m, Usd), Credit(capitalUsd, 200m, Usd)));

        Assert.That(Text(await Stands()), Is.EqualTo(new[]
        {
            "NZD: 1000.00 = 1000.00, 1000.00 = 1000.00", "1010-NZD: 1000.00 - 0.00 = 1000.00 debit", "3010-NZD: 0.00 - 1000.00 = 1000.00 credit",
            "USD: 200.00 = 200.00, 200.00 = 200.00", "1010-USD: 200.00 - 0.00 = 200.00 debit", "3010-USD: 0.00 - 200.00 = 200.00 credit",
        }));

        await Posted(Asked(Debit(Cash1, 10m), Credit(Capital1, 10m), Debit(cashUsd, 7m, Usd), Credit(capitalUsd, 7m, Usd)));
        Assert.That((await Stands()).Currencies.Select(its => (its.Debits, its.Credits)), Is.EqualTo(new[]
        {
            (Money.Of(1010m, Nzd), Money.Of(1010m, Nzd)), (Money.Of(207m, Usd), Money.Of(207m, Usd)),
        }));
    }

    [Test]
    public async Task A_currency_with_no_GL_account_is_there_and_balanced()
    {
        await InFastForward("JPY");

        var balance = await Stands();

        Assert.That(Text(balance), Is.EqualTo(new[] { "JPY: 0 = 0, 0 = 0" }));
        Assert.That(balance.IsBalanced, Is.True);
    }

    [Test]
    public async Task A_core_with_no_business_date_has_no_currency_and_is_balanced()
    {
        await Empty();

        var balance = await Stands();

        Assert.That((balance.Currencies.Count, balance.IsBalanced), Is.EqualTo((0, true)));
    }

    [Test]
    public async Task A_posting_with_one_line_leaves_its_currency_unbalanced()
    {
        await AChart();
        WroteWrongRows = true;
        await Database.WritePosting(First, Debit(Cash1, 25m));

        var balance = await Stands();

        Assert.That(Text(balance)[0], Is.EqualTo("NZD: 25.00 ≠ 0.00, 25.00 ≠ 0.00"));
        Assert.That(balance.IsBalanced, Is.False);
        Assert.That(balance.Unbalanced, Is.EqualTo(new[] { Nzd }));
    }

    [Test]
    public async Task A_posting_that_debits_one_currency_and_credits_another_leaves_both_unbalanced()
    {
        var (_, capitalUsd) = await AChartInTwoCurrencies();
        WroteWrongRows = true;
        await Database.WritePosting(First, Debit(Cash1, 10m), Credit(capitalUsd, 10m, Usd));

        Assert.That((await Stands()).Unbalanced, Is.EqualTo(new[] { Nzd, Usd }));
    }

    [Test]
    public async Task Every_answer_during_business_is_of_one_moment()
    {
        await AChart();
        var business = Task.Run(async () =>
        {
            for (var n = 0; n < 200; n++)
            {
                await Posted(Asked(Debit(Cash1, 1m), Credit(Capital1, 1m)));
            }
        });

        var answers = new List<TrialBalance>();
        while (!business.IsCompleted || answers.Count == 0)
        {
            answers.Add(await Stands());
        }

        await business;
        Assert.That(answers.Select(answer => answer.IsBalanced), Is.All.True);
        Assert.That((await Stands()).Currencies.Single().Debits, Is.EqualTo(Money.Of(200m, Nzd)));
    }

    [Test]
    public async Task It_does_not_wait_for_a_posting_that_is_held_open()
    {
        await AChart();
        await Posted(Asked(Debit(Cash1, 100m), Credit(Capital1, 100m)));
        var asked = Asked(Debit(Cash1, 50m), Credit(Capital1, 50m));
        await using var held = new HeldUseCase<PostingOutcome>(Transactions(), (transaction, token) => Engine().Post(transaction, asked, token));
        Assert.That(await held.Gave(), Is.InstanceOf<PostingOutcome.Posted>());

        Assert.That(Text(await Stands(Short))[0], Is.EqualTo("NZD: 100.00 = 100.00, 100.00 = 100.00"));

        await held.End();
        Assert.That(Text(await Stands())[0], Is.EqualTo("NZD: 150.00 = 150.00, 150.00 = 150.00"));
    }

    [Test]
    public async Task In_a_picture_of_its_caller_it_is_of_the_moment_of_the_first_read()
    {
        await AChart();

        var (before, after) = await Transactions().Picture(
            async (picture, token) =>
            {
                var first = await TrialBalances().AsTheBooksStand(picture, token);
                await Posted(Asked(Debit(Cash1, 1m), Credit(Capital1, 1m)));
                return (first, await TrialBalances().AsTheBooksStand(picture, token));
            },
            CancellationToken.None);

        Assert.That(Text(after), Is.EqualTo(Text(before)));
        Assert.That(Text(await Stands())[0], Is.EqualTo("NZD: 1.00 = 1.00, 1.00 = 1.00"));
    }

    [Test]
    public async Task It_is_read_while_the_business_date_closes()
    {
        await AChart();
        await ThreePostings();
        var before = Text(await Stands());

        Assert.That(await Closing().Start(First, CancellationToken.None), Is.Not.Null);

        Assert.That(Text(await Stands()), Is.EqualTo(before));
    }

    private Task<TrialBalanceAnswer> Stood(int day) => TrialBalances().AtTheCloseOf(Day(day), CancellationToken.None);

    /// <summary>The trial balance at the close of a day, which has closed.</summary>
    private async Task<IReadOnlyList<string>> TextAt(int day)
    {
        var answer = await Stood(day);
        Assert.That(answer, Is.InstanceOf<TrialBalanceAnswer.Found>());
        return Text(((TrialBalanceAnswer.Found)answer).TrialBalance);
    }

    [Test]
    public async Task At_a_close_it_is_as_the_books_stood_then_whatever_comes_later()
    {
        await AChart();
        await Posted(Asked(Debit(Cash1, 1000m), Credit(Capital1, 1000m)));
        var first = await Posted(Asked(Debit(Cash1, 300m), CreditOf(Deposits1, 300m, 7001, 1)));
        await OnDay(2);
        string[] atTheFirstClose =
        [
            "NZD: 1300.00 = 1300.00, 1300.00 = 1300.00", "1010-NZD: 1300.00 - 0.00 = 1300.00 debit", "2010-NZD: 0.00 - 300.00 = 300.00 credit",
            "3010-NZD: 0.00 - 1000.00 = 1000.00 credit",
        ];
        Assert.That(await TextAt(1), Is.EqualTo(atTheFirstClose));

        await Posted(Asked(Debit(Cash1, 50m), CreditOf(Deposits1, 50m, 7001, 2)) with { ValueDate = Day(1) });
        await Posted(Asked(PostingLine.Of(Deposits1, Side.Debit, Money.Of(20m, Nzd), AccountId.Of(7001), LineNumber.Of(3)), Credit(Cash1, 20m)));
        await Open(GlAccountNumber.Of("3020-NZD"), GlAccountType.Equity);
        Assert.That(await Keeping().Keep(Usd, AskedBy.Of("local"), CancellationToken.None), Is.InstanceOf<KeepCurrencyOutcome.Kept>());
        await Open(GlAccountNumber.Of("1010-USD"), GlAccountType.Asset, Usd);

        Assert.That(await TextAt(1), Is.EqualTo(atTheFirstClose), "a credit with a value date of the first day is booked on the second");
        string[] onTheSecondDay =
        [
            "NZD: 1370.00 = 1370.00, 1330.00 = 1330.00", "1010-NZD: 1350.00 - 20.00 = 1330.00 debit", "2010-NZD: 20.00 - 350.00 = 330.00 credit",
            "3010-NZD: 0.00 - 1000.00 = 1000.00 credit", "3020-NZD: 0.00 - 0.00 = 0.00 credit", "USD: 0.00 = 0.00, 0.00 = 0.00", "1010-USD: 0.00 - 0.00 = 0.00 debit",
        ];
        Assert.That(Text(await Stands()), Is.EqualTo(onTheSecondDay));

        await OnDay(3);
        await Reversed(Reversal(first.PostingId, (2, 4)));

        Assert.That(await TextAt(1), Is.EqualTo(atTheFirstClose));
        Assert.That(await TextAt(2), Is.EqualTo(onTheSecondDay));
        Assert.That(Text(await Stands()).Take(3), Is.EqualTo(new[]
        {
            "NZD: 1670.00 = 1670.00, 1030.00 = 1030.00", "1010-NZD: 1350.00 - 320.00 = 1030.00 debit", "2010-NZD: 320.00 - 350.00 = 30.00 credit",
        }));
    }

    [Test]
    public async Task At_a_close_in_a_picture_of_its_caller_it_is_of_the_moment_of_the_first_read()
    {
        await AChart();
        await Posted(Asked(Debit(Cash1, 1m), Credit(Capital1, 1m)));

        var inThePicture = await Transactions().Picture(
            async (picture, token) =>
            {
                await TrialBalances().AsTheBooksStand(picture, token);
                await OnDay(2);
                return await TrialBalances().AtTheCloseOf(picture, Day(1), token);
            },
            CancellationToken.None);

        Assert.That(inThePicture, Is.EqualTo(new TrialBalanceAnswer.NotClosed(Day(1))), "the first day had not closed when the picture first read");
        Assert.That((await TextAt(1))[0], Is.EqualTo("NZD: 1.00 = 1.00, 1.00 = 1.00"));
    }

    [Test]
    public async Task There_is_none_at_a_close_that_has_not_been()
    {
        await AChart();
        await OnDay(3);

        Assert.That(await Stood(3), Is.EqualTo(new TrialBalanceAnswer.NotClosed(Day(3))));
        Assert.That(await Stood(0), Is.EqualTo(new TrialBalanceAnswer.UnknownBusinessDate()));
        Assert.That(await Stood(9), Is.EqualTo(new TrialBalanceAnswer.UnknownBusinessDate()));

        await Closing().Start(Day(3), CancellationToken.None);
        Assert.That(await Stood(3), Is.EqualTo(new TrialBalanceAnswer.NotClosed(Day(3))), "a date that is closing has not closed");
    }

    [Test]
    public async Task A_core_with_no_business_date_has_had_no_close()
    {
        await Empty();

        Assert.That(await Stood(1), Is.EqualTo(new TrialBalanceAnswer.UnknownBusinessDate()));
    }

    [Test]
    public async Task At_a_close_it_shows_that_a_posting_does_not_balance()
    {
        await AChart();
        WroteWrongRows = true;
        await Database.WritePosting(First, Debit(Cash1, 25m));
        await OnDay(2);

        Assert.That(((await Stood(1)) as TrialBalanceAnswer.Found)?.TrialBalance.Unbalanced, Is.EqualTo(new[] { Nzd }));
    }
}
