using System.Text.Json;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R24 to R32, and R69: the external id of a transaction, and the <c>Idempotency-Key</c>.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ExternalIdBehaviourChecks : BehaviourChecks
{
    private const string NotFound = "error.msg.resource.not.found";

    /// <summary>Two accounts, and a deposit of 10.00 on the first with a new external id.</summary>
    private async Task<(CheckAccount First, CheckAccount Second, string Reference, long Id)> TwoAccountsAndADeposit()
    {
        var first = await OpenAccount();
        var second = await OpenAccount();
        var reference = NewTransactionId();
        var id = await Deposit(first, 10.00m, externalId: reference);
        return (first, second, reference, id);
    }

    // ---- R24 to R27 ----

    [Test]
    public async Task R24_an_external_id_in_use_is_refused_403_on_the_same_account_on_another_and_for_a_hold_and_books_nothing()
    {
        var (first, second, reference, _) = await TwoAccountsAndADeposit();

        var refusals = new[]
        {
            await TryDeposit(first, 10.00m, externalId: reference),
            await TryDeposit(second, 10.00m, externalId: reference),
            await TryHold(first, 1.00m, Today, reference),
        };

        foreach (var result in refusals)
        {
            var refusal = AssertIntegrity(result);
            Assert.That(refusal.Entries.Select(entry => entry.Code), Is.EqualTo(new[] { "error.msg.data.integrity.issue" }));
        }

        Assert.That((await Listed(first)).Count, Is.EqualTo(1));
        Assert.That(await Listed(second), Is.Empty);
    }

    [Test]
    public async Task R25_a_transaction_is_read_by_its_external_id_through_its_account_and_refused_404_through_another_or_for_an_id_none_has()
    {
        var (first, second, reference, id) = await TwoAccountsAndADeposit();

        var read = await Get($"{first.Path}/transactions/external-id/{reference}");
        var elsewhere = await Client.Send(HttpMethod.Get, $"{second.Path}/transactions/external-id/{reference}");
        var none = await Client.Send(HttpMethod.Get, $"{first.Path}/transactions/external-id/{NewTransactionId()}");

        Assert.That(Json.Long(read, "id"), Is.EqualTo(id));
        AssertRefused(elsewhere, 404, NotFound, "error.msg.saving.account.trasaction.id.invalid");
        AssertRefused(none, 404, NotFound, "error.msg.saving.account.trasaction.external.id.invalid");
    }

    [Test]
    public async Task R27_one_series_of_ids_for_all_accounts_in_which_a_refused_request_uses_up_an_id()
    {
        var (first, second, reference, id) = await TwoAccountsAndADeposit();
        AssertIntegrity(await TryDeposit(first, 10.00m, externalId: reference));
        AssertIntegrity(await TryDeposit(second, 10.00m, externalId: reference));

        var next = await Deposit(second, 10.00m);

        Assert.That(next, Is.GreaterThan(id + 1));
    }

    [Test]
    public async Task R26_an_undone_transaction_keeps_its_external_id_for_good()
    {
        var (first, _, reference, id) = await TwoAccountsAndADeposit();

        Answered(await TransactionCommand(first, reference, "undo"), "undo");

        var read = Tx.Read(await Get($"{first.Path}/transactions/external-id/{reference}"));
        Assert.That((read.Id, read.Reversed), Is.EqualTo((id, true)));
        AssertIntegrity(await TryDeposit(first, 10.00m, externalId: reference));
    }

    // ---- R69 ----

    [Test]
    public async Task R69_a_transaction_read_by_its_id_shows_its_external_id_an_undone_one_too_and_no_member_when_it_has_none()
    {
        var account = await OpenAccount();
        var bare = MoneyBody(November1, 10_000.00m, externalId: null);
        Assert.That(bare.Remove("externalId"), Is.True);
        var without = Json.Long(Answered(await Client.Send(HttpMethod.Post, DepositPath(account), bare), "deposit"), "resourceId")!.Value;
        var depositReference = NewTransactionId();
        var deposit = await Deposit(account, 100.00m, externalId: depositReference);
        var withdrawalReference = NewTransactionId();
        var withdrawal = await Withdraw(account, 50.00m, externalId: withdrawalReference);
        await PostInterest(account);
        var posting = (await Listed(account)).First(tx => tx.Kind == "interestPosting").Id;

        Task<JsonElement> Read(long id) => Get($"/savingsaccounts/{account.Id}/transactions/{id}");

        Assert.That(Json.Text(await Read(deposit), "externalId"), Is.EqualTo(depositReference));
        Assert.That(Json.Text(await Read(withdrawal), "externalId"), Is.EqualTo(withdrawalReference));
        foreach (var id in new[] { without, posting })
        {
            var read = await Read(id);
            Assert.That(Json.Long(read, "id"), Is.EqualTo(id));
            Assert.That(read.TryGetProperty("externalId", out _), Is.False, read.GetRawText());
        }

        Answered(await TransactionCommand(account, depositReference, "undo"), "undo");

        var undone = await Read(deposit);
        Assert.That((Json.Bool(undone, "reversed"), Json.Text(undone, "externalId")), Is.EqualTo(((bool?)true, depositReference)));
    }

    // ---- R28 to R31 ----

    private string DepositPath(CheckAccount account) => $"{account.Path}/transactions?command=deposit";

    private string WithdrawalPath(CheckAccount account) => $"{account.Path}/transactions?command=withdrawal";

    /// <summary>A refusal read from a response the check sent itself, as the client reads one.</summary>
    private static FineractResult Read(Raw raw) => ResponseReader.Read("POST", "check", raw.Status, raw.Body, holdsPassword: false);

    /// <summary>An account, and a deposit of 7.00 to it under a new key, answered and not from the cache.</summary>
    private async Task<(CheckAccount Account, string Key, Raw First)> AKeyedDeposit()
    {
        var account = await OpenAccount();
        var key = NewKey();
        var first = await SendRaw(HttpMethod.Post, DepositPath(account), MoneyBody(November1, 7.00m, NewTransactionId()), key);
        Assert.That((first.Status, first.FromCache), Is.EqualTo((200, false)), first.Text);
        return (account, key, first);
    }

    [Test]
    public async Task R28_a_repeat_with_the_same_key_is_answered_with_the_first_response_byte_for_byte_from_the_cache_and_books_nothing()
    {
        var account = await OpenAccount();
        var key = NewKey();
        var body = MoneyBody(November1, 7.00m, NewTransactionId());

        var first = await SendRaw(HttpMethod.Post, DepositPath(account), body, key);
        var again = await SendRaw(HttpMethod.Post, DepositPath(account), body, key);
        var other = await SendRaw(HttpMethod.Post, DepositPath(account), MoneyBody(new DateOnly(2026, 11, 2), 9_999.00m, NewTransactionId()), key);

        Assert.That((first.Status, first.FromCache), Is.EqualTo((200, false)), first.Text);
        foreach (var repeat in new[] { again, other })
        {
            Assert.That((repeat.Status, repeat.FromCache), Is.EqualTo((200, true)));
            Assert.That(repeat.Body, Is.EqualTo(first.Body));
        }

        Assert.That(await Balance(account), Is.EqualTo(7.00m));
    }

    [Test]
    public async Task R28_a_key_on_a_GET_does_nothing_the_read_is_made_anew_and_the_key_is_not_taken()
    {
        var account = await OpenAccount();
        await Deposit(account, 7.00m);
        var key = NewKey();

        var first = await SendRaw(HttpMethod.Get, account.Path, key: key);
        await Deposit(account, 5.00m);
        var again = await SendRaw(HttpMethod.Get, account.Path, key: key);
        var deposit = await SendRaw(HttpMethod.Post, DepositPath(account), MoneyBody(November1, 1.00m, NewTransactionId()), key);

        Assert.That((first.Status, first.FromCache, Figure(Summary(first.Json), "accountBalance")), Is.EqualTo((200, false, 7.00m)), first.Text);
        Assert.That((again.Status, again.FromCache, Figure(Summary(again.Json), "accountBalance")), Is.EqualTo((200, false, 12.00m)), again.Text);
        Assert.That((deposit.Status, deposit.FromCache), Is.EqualTo((200, false)), deposit.Text);
        Assert.That(await Balance(account), Is.EqualTo(13.00m));
    }

    [Test]
    public async Task R29_a_key_belongs_to_the_kind_of_request_and_not_to_the_account()
    {
        var (account, key, first) = await AKeyedDeposit();
        var other = await OpenAccount();

        var elsewhere = await SendRaw(HttpMethod.Post, DepositPath(other), MoneyBody(November1, 7.00m, NewTransactionId()), key);
        var withdrawal = await SendRaw(HttpMethod.Post, WithdrawalPath(account), MoneyBody(November1, 1.00m, NewTransactionId()), key);

        Assert.That((elsewhere.Status, elsewhere.FromCache), Is.EqualTo((200, true)));
        Assert.That(elsewhere.Body, Is.EqualTo(first.Body));
        Assert.That(await Listed(other), Is.Empty);
        Assert.That((withdrawal.Status, withdrawal.FromCache), Is.EqualTo((200, false)), withdrawal.Text);
        Assert.That(await Balance(account), Is.EqualTo(6.00m));
    }

    [Test]
    public async Task R29_a_key_of_50_characters_is_taken_and_one_of_51_is_refused_403_and_books_nothing()
    {
        var account = await OpenAccount();
        var stem = NewKey() + "-";
        var fifty = stem + new string('a', 50 - stem.Length);
        var fiftyOne = stem + new string('a', 51 - stem.Length);

        var taken = await SendRaw(HttpMethod.Post, DepositPath(account), MoneyBody(November1, 5.00m, NewTransactionId()), fifty);
        var refused = await SendRaw(HttpMethod.Post, DepositPath(account), MoneyBody(November1, 6.00m, NewTransactionId()), fiftyOne);

        Assert.That((fifty.Length, fiftyOne.Length), Is.EqualTo((50, 51)));
        Assert.That(taken.Status, Is.EqualTo(200), taken.Text);
        AssertIntegrity(Read(refused));
        Assert.That(await Balance(account), Is.EqualTo(5.00m));
    }

    [Test]
    public async Task R30_a_key_remembers_a_refusal()
    {
        var account = await OpenAccount();
        var key = NewKey();
        var body = MoneyBody(November1, 50.00m, NewTransactionId());

        var first = await SendRaw(HttpMethod.Post, WithdrawalPath(account), body, key);
        await Deposit(account, 500.00m);
        var again = await SendRaw(HttpMethod.Post, WithdrawalPath(account), body, key);

        AssertLackOfMoney(Read(first));
        Assert.That(again.FromCache, Is.True);
        AssertLackOfMoney(Read(again));
        Assert.That(await Balance(account), Is.EqualTo(500.00m));
        Answered(await Client.Send(HttpMethod.Post, WithdrawalPath(account), body), "withdrawal without the key");
    }

    [Test]
    public async Task R31_three_deposits_with_one_key_sent_at_once_book_one_transaction_and_are_given_the_same_answer()
    {
        var account = await OpenAccount();
        var key = NewKey();
        var body = MoneyBody(November1, 3.00m, NewTransactionId());

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SendRaw(HttpMethod.Post, DepositPath(account), body, key)));

        Assert.That(responses.Select(response => response.Status), Is.All.EqualTo(200), string.Join(Environment.NewLine, responses.Select(response => response.Text)));
        Assert.That(responses.Select(response => Json.Long(response.Json, "resourceId")).Distinct().Count(), Is.EqualTo(1));
        Assert.That(responses.Count(response => response.FromCache), Is.GreaterThanOrEqualTo(2));
        Assert.That(await Balance(account), Is.EqualTo(3.00m));
    }

    // ---- R32 ----

    [Test]
    public async Task R32_keys_are_kept_the_job_COM_PURG_is_off_and_its_setting_is_not_enabled()
    {
        var job = Job.Read(await Get("/jobs/short-name/COM_PURG"));
        var setting = await Get("/configurations/name/purge-processed-commands-older-than-days");

        Assert.That(job.Active, Is.False);
        Assert.That(Json.Bool(setting, "enabled"), Is.False);
        Assert.That(Json.Long(setting, "value"), Is.EqualTo(30));
    }
}
