namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R24 and R29: the statement feed while the backend is out of reach or a host is stopped. Each test has a bank under
/// test of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class StatementFeedWithoutThemTests(string backend)
{
    [Test]
    public async Task While_the_backend_is_away_the_feed_is_served_as_it_is_stored()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        await account.Debit(30m);
        var consumer = await StatementFeedTests.PulledToTheEnd(bank, account, entries: 2);

        await bank.Backend.GoAway();
        await BankUnderTest.WaitForHealth(bank.Worker, "channels:backend", "degraded");
        await consumer.AskAgainForAll();
        var first = (await consumer.Pull()).Page!;
        await Task.Delay(TimeSpan.FromSeconds(3));
        var second = (await consumer.Pull()).Page!;
        Assert.That((first.Entries.Count, second.Entries.Count), Is.EqualTo((0, 0)));
        Assert.That(second.CheckedDateTime, Is.EqualTo(first.CheckedDateTime), "no check was made");

        await bank.Backend.ComeBack();
        await account.Credit(5m);
        var pulled = await consumer.PullUntil(_ => consumer.Entries.Count > 2);
        Assert.That(pulled.Page!.Entries.Select(entry => entry.Amount), Is.EqualTo(new[] { "5.00" }));
        Assert.That(string.CompareOrdinal(pulled.Page.CheckedDateTime, first.CheckedDateTime), Is.GreaterThan(0));
    }

    [Test]
    public async Task While_bank_worker_is_stopped_the_feed_is_served_as_before()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        await account.Debit(30m);
        var consumer = await StatementFeedTests.PulledToTheEnd(bank, account, entries: 2);

        await bank.StopWorker();

        await consumer.AskAgainForAll();
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);
    }

    [Test]
    public async Task After_both_hosts_stop_and_start_the_consumer_goes_on_from_its_cursor()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        var consumer = await StatementFeedTests.PulledToTheEnd(bank, account, entries: 1);
        await Task.WhenAll(bank.StopApi(), bank.StopWorker());
        await account.Debit(30m);

        // bank-api first: until bank-worker runs, nothing new can be there.
        await bank.StartApi();
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);

        await bank.StartWorker();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("70.00"));
        await consumer.AskAgainForAll();
    }
}
