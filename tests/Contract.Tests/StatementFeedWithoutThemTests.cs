namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R24 and R29: the statement feed while a host is stopped. Each test has a bank under test of its own. The feed while the backend is out of reach is in
/// <see cref="OutOfReachTests"/>.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class StatementFeedWithoutThemTests(string backend)
{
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

        // The debit is booked once intake has stopped, and before bank-api has: a backend may be asked through it.
        await bank.StopWorker();
        await account.Debit(30m);
        await bank.StopApi();

        // bank-api first: until bank-worker runs, nothing new can be there.
        await bank.StartApi();
        Assert.That((await consumer.Pull()).Page!.Entries, Is.Empty);

        await bank.StartWorker();
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        Assert.That(consumer.LastPage!.Balance, Is.EqualTo("70.00"));
        await consumer.AskAgainForAll();
    }
}
