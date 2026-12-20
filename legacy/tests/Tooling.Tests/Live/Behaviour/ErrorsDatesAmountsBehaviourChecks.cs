using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R9 to R14: errors and concurrent writes, dates, and amounts.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed partial class ErrorsDatesAmountsBehaviourChecks : BehaviourChecks
{
    private const string Conflict = "error.msg.platform.service.query.conflict";

    // ---- R9 and R10 ----

    [Test]
    public async Task R9_lack_of_money_and_a_broken_constraint_have_one_status_403_and_are_told_apart_by_their_error_codes()
    {
        var account = await OpenAccount();
        var reference = NewTransactionId();
        await Deposit(account, 10.00m, externalId: reference);

        var withdrawal = await TryWithdraw(account, 50.00m);
        var again = await TryDeposit(account, 10.00m, externalId: reference);

        AssertLackOfMoney(withdrawal);
        AssertIntegrity(again);
    }

    [Test]
    public async Task R10_of_twelve_deposits_sent_at_once_each_is_answered_or_refused_409_and_the_answered_ones_alone_are_booked()
    {
        var account = await OpenAccount();
        using var reading = new CancellationTokenSource();
        var reads = ReadWhileWriting(account, reading.Token);

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => TryDeposit(account, 1.00m)));
        await reading.CancelAsync();
        var (made, disagreed) = await reads;

        foreach (var result in results.OfType<Refusal>())
        {
            Assert.That((result.Status, result.Code, result.Entries.Count), Is.EqualTo((409, Conflict, 0)), result.ToString());
        }

        var answered = results.Count(result => result is Answer);
        var listed = await Listed(account);
        TestContext.Out.WriteLine(
            $"R10: {answered} answered, {results.Length - answered} refused 409. R51: {disagreed} of {made} reads showed a balance that is not the sum of the transactions listed.");
        Assert.That(answered, Is.GreaterThanOrEqualTo(1));
        Assert.That(listed, Has.Count.EqualTo(answered));
        Assert.That(await Balance(account), Is.EqualTo(answered * 1.00m));
    }

    /// <summary>R51: reads the account with its transactions until told to stop, and counts the reads that disagree with themselves.</summary>
    private async Task<(int Made, int Disagreed)> ReadWhileWriting(CheckAccount account, CancellationToken stop)
    {
        var (made, disagreed) = (0, 0);
        while (!stop.IsCancellationRequested)
        {
            var read = await ReadAccount(account);
            var listed = Json.Property(read, "transactions") is { } list
                ? list.EnumerateArray().Select(Tx.Read).Where(tx => !tx.Reversed).Sum(tx => tx.Amount)
                : 0m;
            made++;
            if (Figure(Summary(read), "accountBalance") != listed)
            {
                disagreed++;
            }
        }

        return (made, disagreed);
    }

    // ---- R11 and R12 ----

    [Test]
    public async Task R11_a_deposit_keeps_the_date_it_was_sent_with_and_has_the_business_date_as_its_submittedOnDate()
    {
        var account = await OpenAccount();

        var id = await Deposit(account, 25.00m, new DateOnly(2026, 11, 5));

        var read = await TransactionById(account, id);
        Assert.That((read.Date, read.SubmittedOn), Is.EqualTo((new DateOnly(2026, 11, 5), Today)));
    }

    [Test]
    public async Task R11_a_deposit_dated_after_the_business_date_or_before_the_accounts_activation_is_refused_400()
    {
        var account = await OpenAccount();

        var future = await TryDeposit(account, 25.00m, Today.AddDays(1));
        var early = await TryDeposit(account, 25.00m, new DateOnly(2026, 10, 31));

        AssertInvalid(future, "error.msg.savingsaccount.transaction.in.the.future");
        AssertInvalid(early, "error.msg.savingsaccount.transaction.before.activation.date");
        Assert.That(await Listed(account), Is.Empty);
    }

    [Test]
    public async Task R12_a_customer_and_an_account_dated_after_the_business_date_are_refused_400()
    {
        var (clientId, _) = await OpenCustomer(November1);

        var customer = await Client.Send(HttpMethod.Post, "/clients", CustomerBody("CHK-C-" + Draw(), Today.AddDays(1)));
        var account = await Client.Send(HttpMethod.Post, "/savingsaccounts", AccountBody(clientId, "SNZD", "CHK-A-" + Draw(), Today.AddDays(1)));

        AssertInvalid(customer, "error.msg.clients.submittedOnDate.in.the.future", "error.msg.clients.activationDate.in.the.future");
        AssertInvalid(account, "validation.msg.savingsaccount.summital.cannot.be.a.future.date");
    }

    // ---- R13 and R14 ----

    [Test]
    public async Task R14_an_amount_with_too_many_decimal_places_is_rounded_half_to_even_and_one_that_rounds_to_zero_is_booked_as_zero()
    {
        var first = new DateOnly(2026, 12, 1);
        var account = await OpenAccount(date: first);
        var sent = new[] { 10.005m, 10.015m, 10.025m, 7.1249999m, 0.004m, 0.005m };

        foreach (var amount in sent)
        {
            await Deposit(account, amount, first.AddDays(1));
        }

        Assert.That((await Listed(account)).Select(tx => tx.Amount), Is.EqualTo(new[] { 10.00m, 10.02m, 10.02m, 7.12m, 0.00m, 0.00m }));
        Assert.That(await Balance(account), Is.EqualTo(37.16m));
    }

    [Test]
    public async Task R14_an_amount_sent_as_JSON_text_is_taken_as_the_number()
    {
        var account = await OpenAccount();

        var result = await Client.Send(HttpMethod.Post, $"{account.Path}/transactions?command=deposit", MoneyBody(November1, JsonValue.Create("12.34"), NewTransactionId()));

        var id = Json.Long(Answered(result, "deposit"), "resourceId")!.Value;
        Assert.That((await TransactionById(account, id)).Amount, Is.EqualTo(12.34m));
    }

    [TestCase("0")]
    [TestCase("-5")]
    public async Task R14_an_amount_of_zero_or_below_is_refused_400(string amount)
    {
        var account = await OpenAccount();

        var result = await TryDeposit(account, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture));

        AssertInvalid(result, "validation.msg.savingsaccount.transaction.transactionAmount.not.greater.than.zero");
    }

    [Test]
    public async Task R13_every_amount_in_the_exact_text_of_the_search_a_transaction_and_the_account_has_six_decimal_places()
    {
        var first = new DateOnly(2026, 12, 1);
        var account = await OpenAccount(date: first);
        var id = await Deposit(account, 10.02m, first);

        var texts = new[]
        {
            (await SendRaw(HttpMethod.Get, SearchPath(account))).Text,
            (await SendRaw(HttpMethod.Get, $"{account.Path}/transactions/{id}")).Text,
            (await SendRaw(HttpMethod.Get, account.Path)).Text,
        };

        var amounts = texts.SelectMany(text => AmountField().Matches(text)).ToList();
        Assert.That(
            amounts.Select(match => match.Groups["name"].Value).Distinct(),
            Is.EquivalentTo(new[] { "amount", "runningBalance", "accountBalance", "availableBalance", "interestNotPosted" }));
        Assert.That(amounts.Where(match => !SixPlaces().IsMatch(match.Groups["number"].Value)).Select(match => match.Value), Is.Empty);
    }

    [GeneratedRegex("\"(?<name>amount|runningBalance|accountBalance|availableBalance|interestNotPosted)\":(?<number>-?[0-9][0-9.eE+-]*)")]
    private static partial Regex AmountField();

    [GeneratedRegex(@"^-?[0-9]+\.[0-9]{6}$")]
    private static partial Regex SixPlaces();
}
