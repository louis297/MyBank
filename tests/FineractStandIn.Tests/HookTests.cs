using MyBank.FineractStandIn.Tests.Support;

namespace MyBank.FineractStandIn.Tests;

/// <summary>CH9 R33 and CH11 R19: the hooks a test has, one test for each.</summary>
public sealed class HookTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);

    [Test]
    public async Task It_gives_no_response_to_the_next_requests_and_then_answers()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.GiveNoResponse(1);

        using var limit = new CancellationTokenSource(Short);
        Assert.That(async () => await bank.Call.Send("/businessdate", token: limit.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That((await bank.Call.Send("/businessdate")).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task It_gives_no_response_to_any_request_until_it_comes_back()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.GiveNoResponse();

        for (var n = 0; n < 2; n++)
        {
            using var limit = new CancellationTokenSource(Short);
            Assert.That(async () => await bank.Call.Send("/businessdate", token: limit.Token), Throws.InstanceOf<OperationCanceledException>());
        }

        bank.StandIn.ComeBack();
        Assert.That((await bank.Call.Send("/businessdate")).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task It_gives_no_response_to_a_request_that_names_one_account_and_answers_every_other()
    {
        await using var bank = await Bank.Open();
        var other = bank.StandIn.AddAccount("99-0001-0000002-001", bank.Product);
        var transaction = bank.Account.Deposit(1m);
        other.Deposit(1m);
        bank.StandIn.GiveNoResponseFor(bank.Account);

        foreach (var path in new[]
        {
            $"/savingsaccounts/external-id/{Bank.Number}",
            $"/savingsaccounts/external-id/{Bank.Number}/transactions/external-id/MB-1",
            $"/savingsaccounts/{bank.Account.Id}/transactions/{transaction}",
            Caller.JournalPath(bank.Account.Id, gl: 3, offset: 0, limit: 200),
        })
        {
            using var limit = new CancellationTokenSource(Short);
            Assert.That(async () => await bank.Call.Send(path, token: limit.Token), Throws.InstanceOf<OperationCanceledException>(), path);
        }

        using var ofTheWrite = new CancellationTokenSource(Short);
        Assert.That(async () => await bank.Call.Write("deposit", "5", token: ofTheWrite.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(bank.Account.Transactions, Has.Count.EqualTo(1), "nothing was booked");

        Assert.That((await bank.Call.Send("/businessdate")).Status, Is.EqualTo(200));
        Assert.That((await bank.Call.Balance(other), (await bank.Call.Journal(other)).Count), Is.EqualTo(("1.000000", 1)));

        bank.StandIn.ComeBack();
        Assert.That(await bank.Call.Balance(bank.Account), Is.EqualTo("1.000000"));
    }

    [Test]
    public async Task Gone_it_cuts_every_connection_until_it_comes_back()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.GoAway();

        Assert.That(async () => await bank.Call.Send("/businessdate"), Throws.InstanceOf<HttpRequestException>());

        bank.StandIn.ComeBack();
        Assert.That((await bank.Call.Send("/businessdate")).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task It_answers_after_a_wait()
    {
        await using var bank = await Bank.Open();
        var wait = new TaskCompletionSource();
        bank.StandIn.AnswerNextAfter(wait.Task);

        var asked = bank.Call.Send("/businessdate");
        await Task.Delay(Short);
        Assert.That(asked.IsCompleted, Is.False);

        wait.SetResult();
        Assert.That((await asked).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task It_answers_the_next_request_or_the_next_that_is_named_with_a_status_and_a_body()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.AnswerNextWith(500, "{\"next\":true}");
        bank.StandIn.AnswerNextWith(403, "{\"named\":true}", request => request.Path == "/savingsproducts/1");

        var first = await bank.Call.Send("/businessdate");
        var second = await bank.Call.Send("/businessdate");
        var named = await bank.Call.Send("/savingsproducts/1");
        var after = await bank.Call.Send("/savingsproducts/1");

        Assert.That((first.Status, first.Body.GetRawText()), Is.EqualTo((500, "{\"next\":true}")));
        Assert.That((second.Status, after.Status), Is.EqualTo((200, 200)));
        Assert.That((named.Status, named.Body.GetRawText()), Is.EqualTo((403, "{\"named\":true}")));
    }

    [Test]
    public async Task A_transaction_held_back_has_its_ids_and_is_listed_at_its_place_when_it_is_let_go()
    {
        await using var bank = await Bank.Open();
        bank.Account.Deposit(1m);
        var late = bank.Account.Deposit(2m, heldBack: true);
        bank.Account.Deposit(3m);

        Assert.That(late, Is.EqualTo(2));
        Assert.That((await bank.Call.Journal(bank.Account)).Select(entry => entry[..4]), Is.EqualTo(new[] { "1 S1", "3 S3" }));
        Assert.That(await bank.Call.Balance(bank.Account), Is.EqualTo("4.000000"));

        bank.Account.LetGo(late);

        Assert.That((await bank.Call.Journal(bank.Account)).Select(entry => entry[..4]), Is.EqualTo(new[] { "1 S1", "2 S2", "3 S3" }));
        Assert.That(await bank.Call.Balance(bank.Account), Is.EqualTo("6.000000"));
    }

    [Test]
    public async Task It_runs_a_function_before_the_request_that_is_named()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.Before(request => request.Path.StartsWith("/savingsaccounts", StringComparison.Ordinal), () => bank.Account.Deposit(7m), nth: 2);

        var balances = new List<string>();
        for (var n = 0; n < 3; n++)
        {
            await bank.Call.Get("/businessdate");
            balances.Add(await bank.Call.Balance(bank.Account));
        }

        Assert.That(balances, Is.EqualTo(new[] { "0.000000", "7.000000", "7.000000" }));
    }

    [Test]
    public async Task It_gives_an_account_a_balance_its_journal_does_not_add_up_to()
    {
        await using var bank = await Bank.Open();
        bank.Account.Deposit(1m);

        bank.Account.ShiftBalance(10m);

        Assert.That(await bank.Call.Balance(bank.Account), Is.EqualTo("11.000000"));
        Assert.That(await bank.Call.Journal(bank.Account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task It_keeps_every_request_it_was_sent()
    {
        await using var bank = await Bank.Open();

        await bank.Call.Send("/businessdate");
        await bank.Call.Send("/clients?limit=1", HttpMethod.Post);

        Assert.That(bank.StandIn.Requests.Select(request => request.ToString()), Is.EqualTo(new[] { "GET /businessdate", "POST /clients?limit=1" }));
        Assert.That(bank.StandIn.Requests[1].Parameter("limit"), Is.EqualTo("1"));
        Assert.That(bank.StandIn.Requests[0].Headers["Fineract-Platform-TenantId"], Is.EqualTo("default"));
    }
}
