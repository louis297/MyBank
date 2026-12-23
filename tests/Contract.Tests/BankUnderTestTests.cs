using System.Net;
using System.Text;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R29, R30 and R32: the bank under test starts, the test backend does what the table of R30 says, as far as /health
/// shows it. The tests here have a bank of their own, run one after the other, and each puts back what it changed.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
[Parallelizable(ParallelScope.Self)]
public sealed class BankUnderTestTests(string backend)
{
    private const string BackendCheck = "channels:backend";
    private const string FeedsCheck = "channels:feeds";

    private BankUnderTest _bank = null!;

    [OneTimeSetUp]
    public async Task Start() => _bank = await BankUnderTest.Start(backend);

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_bank is not null)
        {
            await _bank.DisposeAsync();
        }
    }

    [Test]
    public async Task Both_hosts_are_healthy_and_their_backend_answers()
    {
        await BankUnderTest.WaitForHealth(_bank.Api, BackendCheck, "healthy");
        await BankUnderTest.WaitForHealth(_bank.Worker, BackendCheck, "healthy");
    }

    [Test]
    public async Task The_balance_it_tells_is_what_was_booked()
    {
        var account = await _bank.Backend.NewAccount();
        Assert.That(await account.Balance(), Is.Zero);

        await account.Credit(100m);
        var debit = await account.Debit(30.5m);
        await account.Credit(1m, sort: MovementSort.Interest);
        await account.Debit(0.25m, sort: MovementSort.Tax);
        Assert.That(await account.Balance(), Is.EqualTo(70.25m));

        await account.Undo(debit);
        Assert.That(await account.Balance(), Is.EqualTo(100.75m));
    }

    [Test]
    public async Task A_new_account_has_a_feed_that_stops_while_its_balance_differs()
    {
        var account = await _bank.ServedAccount();
        await account.Credit(10m);
        await account.DifferBy(0.01m);
        Assert.That(await account.Balance(), Is.EqualTo(10.01m));
        await BankUnderTest.WaitForHealth(_bank.Api, FeedsCheck, "degraded");

        await account.PutRight();
        Assert.That(await account.Balance(), Is.EqualTo(10m));
        await BankUnderTest.WaitForHealth(_bank.Api, FeedsCheck, "healthy");
    }

    [Test]
    public async Task A_new_business_date_is_the_one_that_the_bank_reads()
    {
        var next = _bank.Backend.BusinessDate.AddDays(1);

        await _bank.Backend.SetBusinessDate(next);

        var (_, body) = await _bank.Api.HealthOnce(
            health => BankUnderTest.HealthCheck(health, BackendCheck)?.TryGetProperty("businessDate", out var date) == true && date.GetString() == $"{next:yyyy-MM-dd}",
            Waiting.Limit);
        Assert.That(body, Does.Contain($"\"businessDate\":\"{next:yyyy-MM-dd}\""));
    }

    [Test]
    public async Task The_backend_goes_out_of_reach_and_comes_back()
    {
        await _bank.Backend.GoAway();
        await BankUnderTest.WaitForHealth(_bank.Api, BackendCheck, "degraded");
        await BankUnderTest.WaitForHealth(_bank.Worker, BackendCheck, "degraded");

        await _bank.Backend.ComeBack();
        await BankUnderTest.WaitForHealth(_bank.Api, BackendCheck, "healthy");
        await BankUnderTest.WaitForHealth(_bank.Worker, BackendCheck, "healthy");
    }
}

/// <summary>CH3 R32: waiting like a client, against a made-up bank.</summary>
public sealed class WaitingTests
{
    [Test]
    public async Task A_wait_ends_with_the_pull_that_got_what_it_waits_for()
    {
        var asked = 0;
        var consumer = Consumer(() => Empty(++asked < 3 ? null : "2026-12-22T01:02:03Z"));

        var pulled = await consumer.PullUntil(got => got.Page?.CheckedDateTime is not null);

        Assert.That((asked, pulled.Page!.CheckedDateTime), Is.EqualTo((3, "2026-12-22T01:02:03Z")));
    }

    [Test]
    public void A_wait_that_is_not_met_fails_with_what_it_last_got()
    {
        var consumer = Consumer(() => Empty(null));

        Assert.That(
            () => consumer.PullUntil(_ => consumer.Entries.Count == 1, within: TimeSpan.FromSeconds(1)),
            Throws.TypeOf<TimeoutException>().With.Message.Contains("99-0001-0000002-000").And.Message.Contains("200").And.Message.Contains(Empty(null)));
    }

    private static ReferenceConsumer Consumer(Func<string> body) => new(
        _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body(), Encoding.UTF8, "application/json") }),
        "99-0001-0000002-000",
        "a-secret",
        new RunIds());

    private static string Empty(string? checkedDateTime) =>
        $$"""{ "entries": [], "cursor": "start", "hasMore": false, "statementBalance": { "amount": "0.00", "currency": "NZD" }{{(checkedDateTime is null ? "" : $", \"checkedDateTime\": \"{checkedDateTime}\"")}} }""";
}
