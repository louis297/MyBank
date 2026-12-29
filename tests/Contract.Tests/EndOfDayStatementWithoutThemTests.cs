using static MyBank.Contract.Tests.EndOfDayStatementTests;
using static MyBank.Contract.Tests.StatementFeedTests;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH8 R26 and R28: the end-of-day statements while a host is stopped. Each test has a bank under test of its own. The statements while the backend is out
/// of reach are in <see cref="OutOfReachTests"/>.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class EndOfDayStatementWithoutThemTests(string backend)
{
    [Test]
    public async Task While_bank_worker_is_stopped_the_statements_are_given_as_before()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (_, consumer, made) = await WithTwoStatements(bank);

        await bank.StopWorker();

        await AssertTheSame(consumer, made);
    }

    [Test]
    public async Task After_both_hosts_stop_and_start_the_statements_are_the_same()
    {
        await using var bank = await BankUnderTest.Start(backend);
        var (_, consumer, made) = await WithTwoStatements(bank);

        await Task.WhenAll(bank.StopApi(), bank.StopWorker());
        await bank.StartHosts();

        await AssertTheSame(consumer, made);
    }

    /// <summary>An account with a statement for each of two dates that have ended, and what the consumer got for them.</summary>
    internal static async Task<(ITestAccount Account, ReferenceConsumer Consumer, IReadOnlyDictionary<string, Stated> Made)> WithTwoStatements(BankUnderTest bank)
    {
        var account = await bank.ServedAccount();
        await account.Credit(100m);
        var consumer = await PulledToTheEnd(bank, account, entries: 1);
        var first = await EndTheDate(bank);
        await account.Debit(30m);
        await consumer.PullUntil(_ => consumer.Entries.Count == 2);
        var second = await EndTheDate(bank);
        return (account, consumer, new Dictionary<string, Stated>
        {
            [first] = await consumer.StatementOnceThere(first),
            [second] = await consumer.StatementOnceThere(second),
        });
    }

    internal static async Task AssertTheSame(ReferenceConsumer consumer, IReadOnlyDictionary<string, Stated> made)
    {
        foreach (var (date, stated) in made)
        {
            await AssertTheSameBytes(consumer, date, stated);
        }
    }
}
