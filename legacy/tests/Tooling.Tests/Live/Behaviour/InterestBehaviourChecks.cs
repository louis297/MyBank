using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG6 R19 to R23, R84, R87 and R88: postInterest, running balances, interest not yet posted, the job SA_PINT, closing, calculateInterest, a year of 366 days, and
/// interest on interest that was not rounded.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class InterestBehaviourChecks : BehaviourChecks
{
    private static readonly DateOnly December1 = new(2026, 12, 1);

    /// <summary>An account with 10,000.00 from 2026-11-01.</summary>
    private async Task<CheckAccount> TenThousandFromNovember1(string product = "SNZD")
    {
        var account = await OpenAccount(product);
        await Deposit(account, 10_000.00m, November1);
        return account;
    }

    [Test]
    public async Task R19_one_month_postInterest_adds_one_interest_posting_and_one_tax_dated_the_first_of_the_next_month_and_a_second_adds_nothing()
    {
        var account = await TenThousandFromNovember1();

        await PostInterest(account);
        var first = await Listed(account);
        await PostInterest(account);
        var second = await Listed(account);

        var added = first.Where(tx => tx.Kind != "deposit").Select(tx => (tx.Kind, tx.Amount, tx.Date, tx.SubmittedOn, tx.ExternalId)).OrderBy(tx => tx.Kind);
        Assert.That(added, Is.EqualTo(new (string, decimal, DateOnly, DateOnly, string?)[]
        {
            ("interestPosting", 30.00m, December1, Today, null),
            ("withholdTax", 5.25m, December1, Today, null),
        }));
        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public async Task R19_an_account_on_SNZD_that_held_nothing_is_posted_interest_of_zero_with_no_tax_and_no_journal_entry()
    {
        var account = await OpenAccount();

        await PostInterest(account);

        var listed = await Listed(account);
        Assert.That(listed.Select(tx => (tx.Kind, tx.Amount)), Is.EqualTo(new[] { ("interestPosting", 0.00m) }));
        Assert.That(await JournalEntries(listed[0].Id), Is.Empty);
    }

    [Test]
    public async Task R19_an_account_on_CNZD_is_posted_nothing()
    {
        var account = await TenThousandFromNovember1("CNZD");

        await PostInterest(account);

        Assert.That((await Listed(account)).Select(tx => tx.Kind), Is.EqualTo(new[] { "deposit" }));
    }

    /// <summary>
    /// R87: at 3.65% a day of 10,000.00 is 1.00 when every day is one of 365, so February 2024 is 29.00. It is 28.92 when a day of a year of 366 days is one of 366.
    /// </summary>
    [Test]
    public async Task R87_a_day_of_a_year_of_366_days_is_one_of_365_and_the_29th_of_February_is_a_day_like_any_other()
    {
        var february1 = new DateOnly(2024, 2, 1);
        var account = await OpenAccount("SNZD", february1);
        await Deposit(account, 10_000.00m, february1);

        await PostInterest(account);

        var listed = await Listed(account);
        var posted = listed.Where(tx => tx.Kind == "interestPosting").OrderBy(tx => tx.Date).ToList();
        TestContext.Out.WriteLine(string.Join(Environment.NewLine, posted.Select(tx => $"{Text(tx.Date)} {tx.Amount}")));
        Assert.That((posted[0].Date, posted[0].Amount), Is.EqualTo((new DateOnly(2024, 3, 1), 29.00m)));
        Assert.That((posted[1].Date, posted[1].Amount), Is.EqualTo((new DateOnly(2024, 4, 1), 31.09m)));
        Assert.That(posted[^1].Date, Is.EqualTo(December1));
        Assert.That(posted, Has.Count.EqualTo(34));
    }

    /// <summary>
    /// R88: 3,417.74 earns 10.594994 in October at 3.65%, which is posted as 10.59. November is 10.285004982 on the interest as it was earned, and 10.284990 on the
    /// interest as it was posted. 15,104.84 earns 46.825004, which is posted as 46.83, and November is 45.454995012 or 45.455010. So each way of working gives
    /// another amount to the minor unit, once above and once below.
    /// </summary>
    [TestCase(3_417.74, 10.59, 10.29)]
    [TestCase(15_104.84, 46.83, 45.45)]
    public async Task R88_interest_is_worked_out_on_the_interest_of_earlier_months_as_it_was_before_it_was_rounded(decimal deposit, decimal october, decimal november)
    {
        var october1 = new DateOnly(2026, 10, 1);
        var account = await OpenAccount("SNZD", october1);
        await Deposit(account, deposit, october1);

        await PostInterest(account);

        var posted = (await Listed(account)).Where(tx => tx.Kind == "interestPosting").OrderBy(tx => tx.Date).Select(tx => (tx.Date, tx.Amount));
        Assert.That(posted, Is.EqualTo(new[] { (November1, october), (December1, november) }));
    }

    [Test]
    public async Task R20_running_balances_follow_the_dates_and_take_the_interest_before_the_tax_whatever_their_ids()
    {
        var october1 = new DateOnly(2026, 10, 1);
        var account = await OpenAccount("SNZD", october1);
        await Deposit(account, 10_000.00m, october1);

        await PostInterest(account);

        var listed = await Listed(account);
        decimal Beside(string kind, DateOnly date) => listed.Single(tx => tx.Kind == kind && tx.Date == date).RunningBalance;
        Assert.That(
            new[] { Beside("interestPosting", November1), Beside("withholdTax", November1), Beside("interestPosting", December1), Beside("withholdTax", December1) },
            Is.EqualTo(new[] { 10_031.00m, 10_025.58m, 10_055.67m, 10_050.40m }));
    }

    [Test]
    public async Task R21_interest_not_yet_posted_counts_the_business_date_and_calculateInterest_changes_nothing_on_an_account_written_to_today()
    {
        var account = await TenThousandFromNovember1();
        await PostInterest(account);

        var before = await ReadAccount(account);
        await AccountCommand(account, "calculateInterest");
        var after = await ReadAccount(account);

        var days = Today.DayNumber - December1.DayNumber + 1;
        var expected = Math.Round(10_030.00m * 0.0001m * days, 2, MidpointRounding.ToEven);
        Assert.That(Figure(Summary(before), "interestNotPosted"), Is.EqualTo(expected));
        Assert.That(Json.Date(Summary(before), "lastInterestCalculationDate"), Is.EqualTo(Today));
        Assert.That(Figures(after), Is.EqualTo(Figures(before)));
        Assert.That(
            after.GetProperty("transactions").EnumerateArray().Select(Tx.Read),
            Is.EqualTo(before.GetProperty("transactions").EnumerateArray().Select(Tx.Read)));
    }

    [Test]
    public async Task R21_after_a_deposit_and_after_a_withdrawal_the_interest_not_yet_posted_is_as_at_the_business_date()
    {
        var account = await OpenAccount();

        await Deposit(account, 10_000.00m, November1);
        var afterDeposit = Json.Date(Summary(await Get(account.Path)), "lastInterestCalculationDate");
        await Withdraw(account, 100.00m, new DateOnly(2026, 11, 2));
        var afterWithdrawal = Json.Date(Summary(await Get(account.Path)), "lastInterestCalculationDate");

        Assert.That((afterDeposit, afterWithdrawal), Is.EqualTo(((DateOnly?)Today, (DateOnly?)Today)));
    }

    private static (decimal Balance, decimal NotPosted, DateOnly? AsAt) Figures(System.Text.Json.JsonElement account) =>
        (Figure(Summary(account), "accountBalance"), Figure(Summary(account), "interestNotPosted"), Json.Date(Summary(account), "lastInterestCalculationDate"));

    [Test]
    public async Task R22_the_job_SA_PINT_ends_as_a_success_and_posts_nothing_under_cash_accounting()
    {
        var account = await TenThousandFromNovember1();

        var job = await RunJob("SA_PINT");

        Assert.That(job.Status, Is.EqualTo(Job.Success));
        Assert.That(job.ErrorMessage, Is.Null.Or.Empty);
        Assert.That(job.Active, Is.False);
        Assert.That((await Listed(account)).Select(tx => tx.Kind), Is.EqualTo(new[] { "deposit" }));

        await PostInterest(account);

        var listed = await Listed(account);
        Assert.That(listed.Where(tx => tx.Kind != "deposit").Select(tx => (tx.Kind, tx.Amount)).OrderBy(tx => tx.Kind),
            Is.EqualTo(new[] { ("interestPosting", 30.00m), ("withholdTax", 5.25m) }));
    }

    [Test]
    public async Task R23_closing_refuses_a_balance_and_with_withdrawBalance_pays_it_out_without_posting_the_interest()
    {
        var account = await TenThousandFromNovember1();

        var refused = await Client.Send(HttpMethod.Post, $"{account.Path}?command=close", Closing(withdrawBalance: false));
        AssertInvalid(refused, "validation.msg.savingsaccount.close.results.in.balance.not.zero");

        Answered(await Client.Send(HttpMethod.Post, $"{account.Path}?command=close", Closing(withdrawBalance: true)), "close");

        var read = await ReadAccount(account);
        var listed = read.GetProperty("transactions").EnumerateArray().Select(Tx.Read).ToList();
        Assert.That(read.GetProperty("status").GetProperty("id").GetInt32(), Is.EqualTo(600));
        Assert.That(listed.Where(tx => tx.Kind == "withdrawal").Select(tx => (tx.Amount, tx.Date)), Is.EqualTo(new[] { (10_000.00m, Today) }));
        Assert.That(listed.Where(tx => tx.Kind == "interestPosting"), Is.Empty);
        Assert.That(Figure(Summary(read), "interestNotPosted"), Is.GreaterThan(0m));
    }

    // ---- R84: calculateInterest where there is nothing to bring up ----

    /// <summary>Asks Fineract to work out an account's interest, by Fineract's id and with no body, as an advance does (LG4 R7).</summary>
    private async Task CalculateInterest(CheckAccount account) =>
        Answered(await Client.Send(HttpMethod.Post, $"/savingsaccounts/{account.Id}?command=calculateInterest"), "calculateInterest");

    /// <summary>The figure of interest, its date, and how many transactions the account has.</summary>
    private async Task<(decimal? NotPosted, DateOnly? AsAt, int Transactions)> InterestOf(CheckAccount account)
    {
        var summary = Summary(await Get(account.Path));
        return (Json.Decimal(summary, "interestNotPosted"), Json.Date(summary, "lastInterestCalculationDate"), (await Listed(account)).Count);
    }

    [Test]
    public async Task R84_calculateInterest_on_an_account_that_never_held_money_leaves_a_figure_of_zero_and_no_date()
    {
        var account = await OpenAccount();

        await CalculateInterest(account);

        Assert.That(await InterestOf(account), Is.EqualTo(((decimal?)0m, (DateOnly?)null, 0)));
    }

    [Test]
    public async Task R84_calculateInterest_on_a_corporate_account_that_holds_money_leaves_a_figure_of_zero_and_no_date()
    {
        var account = await TenThousandFromNovember1("CNZD");
        var before = await InterestOf(account);

        await CalculateInterest(account);

        Assert.That(await InterestOf(account), Is.EqualTo(before).And.EqualTo(((decimal?)0m, (DateOnly?)null, 1)));
    }

    [Test]
    public async Task R84_a_figure_as_at_the_business_date_stays_and_a_closed_account_keeps_what_it_earned_up_to_its_closing()
    {
        var account = await TenThousandFromNovember1();
        await PostInterest(account);
        var before = await InterestOf(account);
        Assert.That(before.AsAt, Is.EqualTo(Today));

        await CalculateInterest(account);
        Assert.That(await InterestOf(account), Is.EqualTo(before));
        await CalculateInterest(account);
        Assert.That(await InterestOf(account), Is.EqualTo(before));

        Answered(await TryClosePaid(account), "close");
        var closed = await InterestOf(account);
        Assert.That(closed.NotPosted, Is.GreaterThan(0m));
        Assert.That(closed.AsAt, Is.EqualTo(Today));

        await CalculateInterest(account);
        Assert.That(await InterestOf(account), Is.EqualTo(closed));
    }

    private JsonObject Closing(bool withdrawBalance)
    {
        var body = new JsonObject { ["closedOnDate"] = Text(Today) };
        if (withdrawBalance)
        {
            body["withdrawBalance"] = true;
        }

        body["dateFormat"] = DateFormat;
        body["locale"] = "en";
        return body;
    }
}
