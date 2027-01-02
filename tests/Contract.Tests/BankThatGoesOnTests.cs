namespace MyBank.Contract.Tests;

/// <summary>CO2 R30: a bank under test goes on with a second test backend on the same database, which has the accounts of the first.</summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.Changes))]
public sealed class BankThatGoesOnTests(string from, string to)
{
    [Test]
    public async Task Both_hosts_go_on_with_the_second_backend_which_has_the_date_and_the_accounts_of_the_first()
    {
        await using var bank = await BankUnderTest.Start(from);
        var first = await bank.ServedAccount();
        await first.Credit(1000m);
        await first.Debit(30.5m);
        var second = await bank.ServedAccount("USD");
        await bank.Consumer(first.Number).PullUntil(got => got.Page?.Entries.Count == 2);
        var date = await bank.Backend.BusinessDate();

        var accounts = await bank.GoOnWith(to, [await AccountThatGoesOn.Of(first), await AccountThatGoesOn.Of(second)]);

        foreach (var host in new[] { bank.Api, bank.Worker })
        {
            await BankUnderTest.WaitForHealth(host, "channels:backend", "healthy");
            await BankUnderTest.WaitForHealth(host, "channels:feeds", "degraded");
        }

        Assert.That(await bank.Backend.BusinessDate(), Is.EqualTo(date));
        Assert.That(accounts.Select(account => (account.Number, account.Currency)), Is.EqualTo(new[] { (first.Number, "NZD"), (second.Number, "USD") }));
        Assert.That((await accounts[0].Balance(), await accounts[1].Balance()), Is.EqualTo((969.5m, 0m)));
        Assert.That(await accounts[0].MovementsAskedFor(), Is.Zero);
        Assert.That((await bank.ReadFeeds()).Values.Select(feed => feed.TryGetProperty("backend", out var backend) ? backend.GetString() : null), Has.Some.EqualTo(from).And.None.EqualTo(to));
    }
}
