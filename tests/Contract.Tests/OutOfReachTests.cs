using static MyBank.Contract.Tests.EndOfDayStatementTests;
using static MyBank.Contract.Tests.EndOfDayStatementWithoutThemTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH3 R24, CH8 R26 and CH9 R27: the bank while its backend is out of reach, which answers no read and no booking. It runs for the backends that have that
/// state (MG1 R30). Each test has a bank under test of its own.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.ThatGoOutOfReach))]
public sealed class OutOfReachTests(string backend)
{
    private const string BackendCheck = "channels:backend";

    [Test]
    public async Task Both_hosts_are_degraded_until_the_backend_comes_back()
    {
        await using var bank = await BankUnderTest.Start(backend);

        await bank.Backend.GoAway();
        await BankUnderTest.WaitForHealth(bank.Api, BackendCheck, "degraded");
        await BankUnderTest.WaitForHealth(bank.Worker, BackendCheck, "degraded");

        await bank.Backend.ComeBack();
        await BankUnderTest.WaitForHealth(bank.Api, BackendCheck, "healthy");
        await BankUnderTest.WaitForHealth(bank.Worker, BackendCheck, "healthy");
    }

    [Test]
    public async Task The_feed_is_served_as_it_is_stored()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        await account.Debit(30m);
        var consumer = await StatementFeedTests.PulledToTheEnd(bank, account, entries: 2);

        await bank.Backend.GoAway();
        await BankUnderTest.WaitForHealth(bank.Worker, BackendCheck, "degraded");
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
    public async Task The_statements_are_given_and_that_of_the_date_that_ended_meanwhile_comes_after()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (account, consumer, made) = await WithTwoStatements(bank);
        await account.Credit(5m);
        await consumer.PullUntil(_ => consumer.Entries.Count == 3);

        await bank.Backend.GoAway();
        await BankUnderTest.WaitForHealth(bank.Worker, BackendCheck, "degraded");
        await AssertTheSame(consumer, made);
        AssertNotMade(await consumer.AskStatement(Text(await bank.Backend.BusinessDate())), "statementNotReady");

        var date = await EndTheDate(bank);
        await bank.Backend.ComeBack();
        Assert.That((await StatementOf(consumer, date)).Entries.Select(stated => stated.Entry.Amount), Is.EqualTo(new[] { "5.00" }));
        await AssertTheSame(consumer, made);
    }
}
