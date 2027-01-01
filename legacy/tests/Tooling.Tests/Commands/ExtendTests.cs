namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// MG8 R10 to R12: <c>extend</c>, which carries a bank on from its baseline: for a bank with dirty data it first has Fineract put its impossible states right, and
/// then it books and advances each business date up to the last one that it is told. The stand-in holds a bank up to 2026-12-05 and has the business date 2026-12-06.
/// </summary>
public sealed class ExtendTests : AdvanceFixture
{
    private static readonly DateOnly Closed = new(2026, 12, 5);
    private static readonly DateOnly Sixth = new(2026, 12, 6);
    private static readonly DateOnly Seventh = new(2026, 12, 7);
    private static readonly DateOnly Eighth = new(2026, 12, 8);

    [SetUp]
    public void JobsOff() => Bank.SwitchJobsOff();

    private async Task<int> Extend(params string[] words)
    {
        var run = Run(["extend", .. words]);
        await Time.RunUntil(run, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(900));
        return await run;
    }

    /// <summary>The baseline of a bank, with its impossible states written when it has any.</summary>
    private async Task HoldsTheBaseline(BankInput input)
    {
        Bank.Holds(PlansTo(input, Closed));
        Bank.BusinessDate = Sixth;
        if (input.DirtyData)
        {
            Docker.Respond = call => Bank.Psql(call.Arguments[^1]);
            Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Done), Error.ToString());
            Docker.Forget();
            Output.GetStringBuilder().Clear();
        }
    }

    /// <summary>The writes from a request on, as method and path.</summary>
    private List<string> WritesFrom(int sent) => [.. Bank.Requests.Skip(sent).Where(request => !request.StartsWith("GET ", StringComparison.Ordinal))];

    private static bool IsCalculateInterest(string request) => request.EndsWith("?command=calculateInterest", StringComparison.Ordinal);

    /// <summary>The writes of the booking and the advance of each date, in order, with the interest of every active account in the last advance.</summary>
    private IEnumerable<string> WritesOf(BankInput input, DateOnly from, DateOnly last) =>
        PlansTo(input, last).Where(plan => plan.Date >= from).SelectMany(plan => (IEnumerable<string>)
        [
            .. WritesOf(plan.Steps),
            .. plan.Date == last
                ? Bank.Accounts.Values.Where(account => account.Status == 300).OrderBy(account => account.Id).Select(account => AdvanceCalculateInterestTests.CalculateInterest(account.Id))
                : [],
            StartJob,
            Move,
        ]);

    [Test]
    public async Task Each_date_up_to_the_last_is_booked_and_advanced_and_the_last_advance_alone_asks_for_the_interest_of_every_active_account()
    {
        await HoldsTheBaseline(BankInput.Default);

        var exit = await Extend("last=2026-12-08");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WritesFrom(0), Is.EqualTo(WritesOf(BankInput.Default, Sixth, Eighth)));
        Assert.That(WritesFrom(0).Count(IsCalculateInterest), Is.Positive);
        Assert.That(Bank.BusinessDate, Is.EqualTo(Eighth.AddDays(1)));
        Assert.That(Docker.Calls, Is.Empty, "it removes, starts, loads and corrupts nothing");
        Assert.That(OutputLines[^1], Does.Contain("seed=1 first=2026-11-01 customers=100 dirty=no").And.Contain("2026-12-06").And.Contain("2026-12-08").And.Contain("2026-12-09"));
    }

    [Test]
    public async Task The_interest_of_a_month_is_posted_in_the_advance_of_the_first_day_of_the_next()
    {
        var december = new DateOnly(2026, 12, 1);
        Bank.Holds(PlansTo(december.AddDays(-1)));
        Bank.BusinessDate = december;

        var exit = await Extend("last=2026-12-01");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.InterestPostings.Select(posting => posting.Date).Distinct(), Is.EqualTo(new[] { december }));
    }

    // ---- R11: the impossible states first ----

    [Test]
    public async Task Before_the_first_booking_each_active_account_with_an_impossible_state_is_asked_to_work_out_its_interest_in_the_order_of_the_numbers()
    {
        await HoldsTheBaseline(BankInput.Migration);
        var states = ImpossibleState.Of(BankInput.Migration, Closed);
        var used = PlansTo(BankInput.Migration, Sixth)[^1].Steps.Where(step => step.Account is not null).Select(step => step.Account!.Number.ToString()).ToHashSet();
        var closed = states.Select(state => state.Account.Number.ToString()).Last(number => !used.Contains(number));
        Bank.Accounts[closed].Status = 600;
        var named = DirtyDataList.Of(BankInput.Migration, Closed).Records
            .Where(record => record.Kind is DirtyKind.BelowZero or DirtyKind.Fraction)
            .Select(record => record.Line.Split(' ')[1])
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.That(named, Has.Count.EqualTo(states.Count).And.Member(closed));
        var sent = Bank.Requests.Count;

        var exit = await Extend("last=2026-12-06", "migration");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        string[] expected = [.. named.Where(number => number != closed).Select(number => AdvanceCalculateInterestTests.CalculateInterest(Bank.Accounts[number].Id))];
        var writes = WritesFrom(sent);
        Assert.That(writes.Take(expected.Length), Is.EqualTo(expected));
        Assert.That(writes.Skip(expected.Length), Is.EqualTo(WritesOf(BankInput.Migration, Sixth, Sixth)));
        Assert.That(Network.Sent.Where(request => request.Uri.Query.Contains("calculateInterest", StringComparison.Ordinal)).Select(request => request.Body), Is.All.Null);
        Assert.That(states.Select(state => Bank.Accounts[state.Account.Number.ToString()]).Where(account => account.Status == 300).Select(account => account.WrittenBalance), Is.All.Null);
    }

    [Test]
    public async Task A_bank_without_dirty_data_has_no_impossible_state_to_put_right()
    {
        await HoldsTheBaseline(BankInput.Default);

        Assert.That(await Extend("last=2026-12-06"), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(WritesFrom(0)[0], Is.EqualTo(WritesOf(PlansTo(Sixth)[^1].Steps).First()));
    }

    [Test]
    public async Task A_refusal_of_one_of_them_stops_extend_before_it_books_anything()
    {
        await HoldsTheBaseline(BankInput.Migration);
        var second = ImpossibleState.Of(BankInput.Migration, Closed)[1].Account.Number.ToString();
        Bank.Interfere = sent => FakeBank.Below(sent) == $"/savingsaccounts/{Bank.Accounts[second].Id}?command=calculateInterest"
            ? FakeBank.Interference.Refused(409, "error.msg.platform.service.query.conflict")
            : null;
        var sent = Bank.Requests.Count;

        var exit = await Extend("last=2026-12-06", "migration");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(second).And.Contain("error.msg.platform.service.query.conflict"));
        Assert.That(WritesFrom(sent), Has.Count.EqualTo(2).And.All.EndsWith("?command=calculateInterest"));
    }

    /// <summary>LG3 R23 and MG6 R5: Fineract does not say which bank it holds. The first booking finds that it is another.</summary>
    [Test]
    public async Task A_Fineract_that_holds_another_bank_is_refused_by_the_first_booking_and_no_transaction_was_added_or_changed()
    {
        await HoldsTheBaseline(BankInput.Default);
        List<string> Held() => [.. Bank.Accounts.Values.SelectMany(account => account.Transactions).Select(transaction => $"{transaction.Id} {transaction.Code} {transaction.Amount} {transaction.Reversed}")];
        var before = Held();

        var exit = await Extend("last=2026-12-08", "migration");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("extend stopped at book of 2026-12-06").And.Contain("2026-12-05"));
        Assert.That(Held(), Is.EqualTo(before));
        Assert.That(WritesFrom(0), Is.All.EndsWith("?command=calculateInterest"));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Sixth));
    }

    // ---- R10 and R12: where it begins, where it stops, and a second one ----

    [Test]
    public async Task A_bank_that_is_past_the_last_date_already_is_sent_one_read()
    {
        await HoldsTheBaseline(BankInput.Migration);
        var sent = Bank.Requests.Count;

        var exit = await Extend("last=2026-12-05", "migration");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests.Skip(sent), Is.EqualTo(new[] { "GET /businessdate" }));
        Assert.That(OutputLines, Has.Length.EqualTo(1));
        Assert.That(OutputLines[0], Does.StartWith("Nothing was changed").And.Contain("2026-12-05"));
    }

    [Test]
    public async Task A_bank_that_is_further_than_the_day_after_the_last_date_is_refused_with_both_dates()
    {
        await HoldsTheBaseline(BankInput.Default);

        var exit = await Extend("last=2026-12-04");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("2026-12-06").And.Contain("2026-12-04"));
        Assert.That(WritesFrom(0), Is.Empty);
    }

    [Test]
    public async Task A_Fineract_with_no_business_date_is_refused()
    {
        Bank.BusinessDate = null;

        var exit = await Extend("last=2026-12-08");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("business date"));
        Assert.That(WritesFrom(0), Is.Empty);
    }

    [Test]
    public async Task A_booking_that_is_refused_stops_extend_with_its_date_and_the_same_command_again_goes_on_there()
    {
        await HoldsTheBaseline(BankInput.Default);
        var refuse = true;
        Bank.Interfere = sent => refuse && Bank.BusinessDate == Seventh && sent.Uri.Query.Contains("command=deposit", StringComparison.Ordinal)
            ? FakeBank.Interference.Refused(403, "validation.msg.domain.rule.violation", "error.msg.made.up")
            : null;

        Assert.That(await Extend("last=2026-12-08"), Is.EqualTo(Command.Failed));

        Assert.That(Error.ToString(), Does.Contain("extend stopped at book of 2026-12-07").And.Contain("error.msg.made.up"));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Seventh));
        Assert.That(Bank.Accounts.Values.SelectMany(account => account.Transactions).Where(transaction => transaction.Date > Seventh), Is.Empty);

        refuse = false;
        Assert.That(await Extend("last=2026-12-08"), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(Bank.BusinessDate, Is.EqualTo(Eighth.AddDays(1)));
        foreach (var step in PlansTo(Eighth).Where(plan => plan.Date >= Sixth).SelectMany(plan => plan.Steps).Where(step => step.Amount is not null))
        {
            Assert.That(Bank.Accounts[step.Account!.Number.ToString()].Transactions.Count(transaction => transaction.ExternalId == step.Reference), Is.EqualTo(1), step.Line);
        }

        Assert.That(OutputLines[^1], Does.Contain("2026-12-07").And.Contain("2026-12-08").And.Contain("2026-12-09"));
    }

    [Test]
    public async Task An_advance_that_fails_stops_extend_with_its_date()
    {
        await HoldsTheBaseline(BankInput.Default);
        Bank.JobOutcome = date => date == Seventh ? ("failed", "Made up for a test.") : ("success", null);

        Assert.That(await Extend("last=2026-12-08"), Is.EqualTo(Command.Failed));

        Assert.That(Error.ToString(), Does.Contain("extend stopped at advance of 2026-12-07").And.Contain("Made up for a test."));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Seventh));
    }
}
