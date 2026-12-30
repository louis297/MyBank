using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG6 R73 to R81, which MG6 added: client identifiers, a product whose rate changes, accounts dated long before,
/// blocked, closed and never approved accounts, a hold that stops nothing, and the journal by date.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IdentifiersAndDirtyDataBehaviourChecks : BehaviourChecks
{
    private const string RuleBroken = "validation.msg.domain.rule.violation";
    private const string IdentifierCode = "/codes/name/Customer%20Identifier";
    private const string IrdNumber = "IRD number";

    private static readonly DateOnly December1 = new(2026, 12, 1);

    // ---- R73 ----

    [Test]
    public async Task R73_a_customer_has_one_identifier_of_a_type_and_no_two_customers_have_the_same_key_of_it()
    {
        var types = await IdentifierTypes();
        var ird = types[IrdNumber];
        var first = await OpenCustomer(November1);
        var second = await OpenCustomer(November1);
        var third = await OpenCustomer(November1);
        var h = Draw();
        var key = "CHK-I-" + h;
        var fifty = ("CHK-I-" + h + " ").PadRight(50, 'x');

        AssertRefused(
            await Client.Send(HttpMethod.Post, $"/codes/{types[""]}/codevalues", CodeValueBody()), 403, "error.msg.code.value.duplicate.label");

        Answered(await Identify(first.Id, ird, key), "the first identifier");
        AssertRefused(await Identify(first.Id, ird, key + "-2"), 403, RuleBroken, "error.msg.clientIdentifier.type.duplicate");
        AssertRefused(await Identify(second.Id, ird, key), 403, RuleBroken, "error.msg.clientIdentifier.identityKey.duplicate");
        Answered(await Identify(second.Id, ird, key.Insert(8, "-")), "the same key with a hyphen more");
        AssertInvalid(await Identify(first.Id, types["Passport"], " "), "validation.msg.clientIdentifier.documentKey.cannot.be.blank");
        AssertRefused(await Identify(first.Id, types["Passport"], fifty + "x"), 403, "error.msg.clientIdentifier.unknown.data.integrity.issue");
        Answered(await Identify(first.Id, types["Passport"], fifty), "a key of 50 characters");
        var failure = await Assert.ThrowsAsync<FineractFailure>(() => Client.Send(
            HttpMethod.Post, $"/clients/{third.Id}/identifiers", new JsonObject { ["documentTypeId"] = ird, ["documentKey"] = key + "-3" }));
        Assert.That((failure!.Kind, failure.Status), Is.EqualTo((FailureKind.Unexpected, (int?)500)));

        Assert.That(await Identifiers(first.Id), Is.EquivalentTo(new[] { (IrdNumber, key), ("Passport", fifty) }));
        Assert.That(await Identifiers(second.Id), Is.EqualTo(new[] { (IrdNumber, key.Insert(8, "-")) }));
        Assert.That(await Identifiers(third.Id), Is.Empty);
        failure = await Assert.ThrowsAsync<FineractFailure>(() => Client.Send(HttpMethod.Get, $"/clients/external-id/{first.ExternalId}/identifiers"));
        Assert.That((failure!.Kind, failure.Status), Is.EqualTo((FailureKind.Unexpected, (int?)404)));
        Assert.That((await Get($"/clients/external-id/{first.ExternalId}")).GetRawText(), Does.Not.Contain(key));
    }

    /// <summary>
    /// Fineract's id of each type of identifier, by name, and of the code itself under the empty name. The type
    /// <c>IRD number</c>, which <c>load</c> adds (MG6 R6), is created when it is missing.
    /// </summary>
    private async Task<Dictionary<string, long>> IdentifierTypes()
    {
        var code = Json.Long(await Get(IdentifierCode), "id")!.Value;
        var values = (await Get(IdentifierCode + "/codevalues")).EnumerateArray().ToDictionary(value => Json.Text(value, "name")!, value => Json.Long(value, "id")!.Value);
        if (!values.ContainsKey(IrdNumber))
        {
            var created = Answered(await Client.Send(HttpMethod.Post, $"/codes/{code}/codevalues", CodeValueBody()), "the code value");
            values[IrdNumber] = Json.Long(created, "subResourceId")!.Value;
        }

        Assert.That(values, Has.Count.EqualTo(5));
        values[string.Empty] = code;
        return values;
    }

    private static JsonObject CodeValueBody() => new() { ["name"] = IrdNumber, ["position"] = 5, ["isActive"] = true };

    private Task<FineractResult> Identify(long clientId, long typeId, string key) => Client.Send(
        HttpMethod.Post, $"/clients/{clientId}/identifiers", new JsonObject { ["documentTypeId"] = typeId, ["documentKey"] = key, ["status"] = "Active" });

    private async Task<List<(string Type, string Key)>> Identifiers(long clientId) =>
        [.. (await Get($"/clients/{clientId}/identifiers")).EnumerateArray().Select(entry =>
        {
            Assert.That(Json.Text(entry, "status"), Is.EqualTo("clientIdentifierStatusType.active"));
            return (Json.Text(Json.Property(entry, "documentType"), "name")!, Json.Text(entry, "documentKey")!);
        })];

    // ---- R74 ----

    [Test]
    public async Task R74_an_account_keeps_the_rate_it_was_opened_with_when_the_rate_of_its_product_changes()
    {
        var product = await CheckProduct("KRNZ");
        var before = Json.Decimal(await Get($"/savingsproducts/{product}"), "nominalAnnualInterestRate")!.Value;
        var after = before == 3.65m ? 4.38m : 3.65m;
        var old = await OpenAccount("KRNZ");
        await Deposit(old, 10_000.00m);

        Answered(await Client.Send(HttpMethod.Put, $"/savingsproducts/{product}", RateBody(after)), "the change of the rate");

        var young = await OpenAccount("KRNZ");
        await Deposit(young, 10_000.00m);
        foreach (var (account, rate) in new[] { (old, before), (young, after) })
        {
            Assert.That(Json.Decimal(await Get(account.Path), "nominalAnnualInterestRate"), Is.EqualTo(rate));
            await PostInterest(account);
            Assert.That((await Listed(account)).Where(tx => tx.Kind == "interestPosting").Select(tx => tx.Amount), Is.EqualTo(new[] { rate == 3.65m ? 30.00m : 36.00m }));
        }

        AssertInvalid(
            await Client.Send(HttpMethod.Put, old.Path, RateBody(after)),
            "validation.msg.savingsaccount.modify.not.in.submittedandpendingapproval.state");
    }

    private static JsonObject RateBody(decimal rate) => new() { ["nominalAnnualInterestRate"] = rate, ["locale"] = "en" };

    // ---- R75 and R76 ----

    [Test]
    public async Task R75_R76_an_account_dated_long_before_is_posted_every_month_since_and_its_last_active_transaction_date_is_its_deposits()
    {
        var day = new DateOnly(2025, 3, 11);
        AssertInvalid(
            await Client.Send(HttpMethod.Post, "/clients", CustomerBody("CHK-C-" + Draw(), new DateOnly(2008, 12, 31))),
            "error.msg.clients.activationDate.cannot.be.before.office.activation.date");
        var customer = await OpenCustomer(day);
        AssertInvalid(
            await Client.Send(HttpMethod.Post, "/savingsaccounts", AccountBody(customer.Id, "SUSD", "CHK-A-" + Draw(), new DateOnly(2025, 3, 1))),
            "validation.msg.savingsaccount.summital.cannot.be.before.client.activation.date");
        var account = await OpenAccountFor(customer.Id, customer.ExternalId, "SUSD", day);
        await Deposit(account, 1_000.00m, day);
        Assert.That(LastActive(await Get(account.Path)), Is.EqualTo(day));

        await PostInterest(account);

        var months = Enumerable.Range(0, 21).Select(month => new DateOnly(2025, 4, 1).AddMonths(month)).ToArray();
        Assert.That(months[^1], Is.EqualTo(December1));
        var listed = await Listed(account);
        Assert.That(listed.Where(tx => tx.Kind == "interestPosting").Select(tx => tx.Date).Order(), Is.EqualTo(months));
        Assert.That(listed.Where(tx => tx.Kind == "withholdTax").Select(tx => tx.Date).Order(), Is.EqualTo(months));
        Assert.That(LastActive(await Get(account.Path)), Is.EqualTo(day));

        var hold = NewTransactionId();
        Answered(await TryHold(account, 100.00m, Today, hold), "hold");
        Answered(await TryRelease(account, hold, NewTransactionId()), "release");
        Assert.That(LastActive(await Get(account.Path)), Is.EqualTo(day));
    }

    [Test]
    public async Task R76_with_no_deposit_and_no_withdrawal_the_last_active_transaction_date_is_the_day_of_activation_and_an_undo_moves_it_back()
    {
        var account = await OpenAccount("CNZD");
        var tenth = new DateOnly(2026, 11, 10);
        var twelfth = new DateOnly(2026, 11, 12);
        var deposit = NewTransactionId();
        var withdrawal = NewTransactionId();
        async Task<DateOnly?> Now() => LastActive(await Get(account.Path));

        Assert.That(await Now(), Is.EqualTo(November1));
        await Deposit(account, 100.00m, tenth, deposit);
        Assert.That(await Now(), Is.EqualTo(tenth));
        await Withdraw(account, 10.00m, twelfth, withdrawal);
        Assert.That(await Now(), Is.EqualTo(twelfth));
        Answered(await TransactionCommand(account, withdrawal, "undo"), "undo of the withdrawal");
        Assert.That(await Now(), Is.EqualTo(tenth));
        Answered(await TransactionCommand(account, deposit, "undo"), "undo of the deposit");
        Assert.That(await Now(), Is.EqualTo(November1));
    }

    private static DateOnly? LastActive(JsonElement account) => Json.Date(account, "lastActiveTransactionDate");

    // ---- R77 ----

    [TestCase("block")]
    [TestCase("blockDebit")]
    [TestCase("blockCredit")]
    public async Task R77_a_blocked_account_is_posted_interest_and_takes_a_hold_and_a_release_and_is_not_closed(string command)
    {
        var account = await OpenAccount();
        await Deposit(account, 10_000.00m);
        var hold = NewTransactionId();
        Answered(await TryHold(account, 100.00m, Today, hold), "hold");
        await Block(account, command);

        await PostInterest(account);

        Assert.That(
            (await Listed(account)).Where(tx => tx.Kind is "interestPosting" or "withholdTax").Select(tx => (tx.Kind, tx.Amount)).OrderBy(tx => tx.Kind),
            Is.EqualTo(new[] { ("interestPosting", 30.00m), ("withholdTax", 5.25m) }));
        await AccountCommand(account, "calculateInterest");
        Answered(await TryRelease(account, hold, NewTransactionId()), "release");
        Answered(await TryHold(account, 50.00m, Today, NewTransactionId()), "a second hold");
        AssertInvalid(
            await TryClosePaid(account),
            "validation.msg.savingsaccount.account.is.in.blocked.state",
            "validation.msg.savingsaccount.amount.is.on.hold.release.the.amount.to.continue");
    }

    [Test]
    public async Task R77_an_account_that_holds_nothing_is_closed_with_withdrawBalance_and_gets_no_transaction()
    {
        var account = await OpenAccount();

        Answered(await TryClosePaid(account), "close");

        Assert.That(StatusOf(await Get(account.Path)), Is.EqualTo(600));
        Assert.That(await Listed(account), Is.Empty);
    }

    // ---- R78 ----

    [Test]
    public async Task R78_a_hold_stops_neither_a_back_dated_transaction_nor_an_undo()
    {
        var account = await OpenAccount("CNZD");
        await Deposit(account, 1_000.00m);
        var deposit = NewTransactionId();
        var withdrawal = NewTransactionId();
        await Deposit(account, 500.00m, new DateOnly(2026, 11, 10), deposit);
        await Withdraw(account, 200.00m, new DateOnly(2026, 11, 12), withdrawal);
        Answered(await TryHold(account, 300.00m, Today, NewTransactionId()), "hold");

        async Task Holds(decimal balance)
        {
            var read = await Get(account.Path);
            Assert.That((Figure(Summary(read), "accountBalance"), Figure(read, "savingsAmountOnHold")), Is.EqualTo((balance, 300.00m)));
        }

        await Holds(1_300.00m);
        await Deposit(account, 40.00m, new DateOnly(2026, 11, 20));
        await Holds(1_340.00m);
        await Withdraw(account, 30.00m, new DateOnly(2026, 11, 21));
        await Holds(1_310.00m);
        Answered(await TransactionCommand(account, withdrawal, "undo"), "undo of the withdrawal");
        await Holds(1_510.00m);
        Answered(await TransactionCommand(account, deposit, "undo"), "undo of the deposit");
        await Holds(1_010.00m);
    }

    // ---- R79 ----

    [Test]
    public async Task R79_postInterest_on_an_account_that_was_paid_out_and_closed_leaves_a_closed_account_with_a_balance()
    {
        var account = await OpenAccount();
        await Deposit(account, 5_000.00m, new DateOnly(2026, 11, 20));
        Answered(await TryClosePaid(account), "close");
        Assert.That((await Listed(account)).Select(tx => tx.Kind), Has.None.EqualTo("interestPosting"));

        await PostInterest(account);

        var read = await Get(account.Path);
        var listed = await Listed(account);
        Assert.That((StatusOf(read), Figure(Summary(read), "accountBalance")), Is.EqualTo((600, 4.54m)));
        Assert.That(
            listed.Where(tx => tx.Kind is "interestPosting" or "withholdTax").Select(tx => (tx.Kind, tx.Amount, tx.Date)).OrderBy(tx => tx.Kind),
            Is.EqualTo(new[] { ("interestPosting", 5.50m, December1), ("withholdTax", 0.96m, December1) }));
        AssertInvalid(await TryWithdraw(account, 1.00m, Today), "error.msg.savingsaccount.transaction.account.is.not.active");

        await PostInterest(account);

        Assert.That(await Listed(account), Is.EqualTo(listed));
    }

    // ---- R80 ----

    [Test]
    public async Task R76_R80_an_account_that_was_never_approved_is_in_the_list_and_takes_no_deposit_and_no_interest()
    {
        var (clientId, customer) = await OpenCustomer(November1);
        var externalId = "CHK-A-" + Draw();
        var created = await Write("/savingsaccounts", AccountBody(clientId, "SNZD", externalId, November1));
        var account = new CheckAccount(externalId, Json.Long(created, "savingsId")!.Value, clientId, customer);

        AssertInvalid(await TryDeposit(account, 10.00m, Today), "error.msg.savingsaccount.transaction.account.is.not.active");
        await PostInterest(account);

        var read = await Get(account.Path);
        Assert.That((StatusOf(read), Json.Text(Json.Property(read, "status"), "code")), Is.EqualTo((100, "savingsAccountStatusType.submitted.and.pending.approval")));
        Assert.That(LastActive(read), Is.Null);
        Assert.That(await Listed(account), Is.Empty);
        var entry = (await Get("/savingsaccounts?offset=0&limit=5&orderBy=id&sortOrder=DESC")).GetProperty("pageItems").EnumerateArray()
            .Single(listed => Json.Text(listed, "externalId") == externalId);
        Assert.That((StatusOf(entry), Figure(Summary(entry), "accountBalance"), Json.Date(Summary(entry), "lastInterestCalculationDate")), Is.EqualTo((100, 0m, (DateOnly?)null)));
    }

    private static int StatusOf(JsonElement account) => account.GetProperty("status").GetProperty("id").GetInt32();

    // ---- R81 ----

    [Test]
    public async Task R81_the_journal_by_date_gives_the_latest_date_and_its_highest_id_carries_the_figure_of_the_GL_account()
    {
        var account = await OpenAccount("CNZD");
        await Deposit(account, 10.00m, Today);
        await Deposit(account, 20.00m, new DateOnly(2026, 11, 5));
        Assert.That((await RunJob(Job.Used)).Status, Is.EqualTo(Job.Success));

        var ids = await GlAccountIds();
        foreach (var code in new[] { "2010-NZD", "1010-NZD" })
        {
            var byDate = $"/journalentries?glAccountId={ids[code]}&toDate={Text(Today)}&dateFormat={DateFormat}&locale=en&limit=1";
            var latest = Entry.Read((await Get($"{byDate}&orderBy=entry_date&sortOrder=DESC")).GetProperty("pageItems")[0]);
            Assert.That(latest.Date, Is.EqualTo(Today), code);

            var entry = Entry.Read((await Get($"{byDate}&fromDate={Text(latest.Date)}&orderBy=id&sortOrder=DESC&runningBalance=true")).GetProperty("pageItems")[0]);
            Assert.That((entry.Date, entry.Computed, entry.RunningBalance), Is.EqualTo((Today, true, await TrialBalanceFigure(code))), code);

            var failure = await Assert.ThrowsAsync<FineractFailure>(() => Client.Send(HttpMethod.Get, $"{byDate}&orderBy=entryDate&sortOrder=DESC"));
            Assert.That((failure!.Kind, failure.Status), Is.EqualTo((FailureKind.Unexpected, (int?)500)));
        }
    }
}
