using System.Net;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using MyBank.TestSupport.Fineract;

namespace MyBank.Hosts.Tests;

/// <summary>CH9 R36 to R38: bank-worker beside a real Fineract that is the baseline. It is skipped without the two variables of R36.</summary>
public sealed class LegacyBankChecks
{
    [Test]
    public async Task The_feeds_of_the_six_corporate_accounts_agree_with_Fineract_and_none_is_stopped()
    {
        using var bank = LegacyBank.Open();
        var expected = new List<FeedRow>();
        foreach (var (number, _) in LegacyBank.CorporateAccounts)
        {
            var booked = (await bank.Transactions(number)).Count(transaction => transaction is { Type: "deposit" or "withdrawal", Reversed: false });
            expected.Add(new(number, booked, booked, await bank.Balance(number), Stopped: false));
        }

        await using var database = await TestRun.FreshDatabase();
        foreach (var (number, currency) in LegacyBank.CorporateAccounts)
        {
            await Feeds.Start(database, number, currency);
        }

        var variables = Variables.Of(database).WithFineract(bank.Address);
        variables["Fineract__Password"] = bank.Password;
        variables["Channels__Intake__Interval"] = "00:00:01";
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, "bank-worker did not start");

        var feeds = await Feeds.Once(database, feeds => feeds.SequenceEqual(expected));
        var date = (await bank.BusinessDate()).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var (status, body) = await process.HealthOnce(health => health.GetProperty("checks").EnumerateArray().Any(check => check.TryGetProperty("businessDate", out _)));

        Assert.That(feeds, Is.EqualTo(expected));
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        using var health = JsonDocument.Parse(body);
        var backend = health.RootElement.GetProperty("checks").EnumerateArray().Single(check => check.GetProperty("name").GetString() == "channels:backend");
        Assert.That(backend.GetRawText(), Does.StartWith($"{{\"name\":\"channels:backend\",\"status\":\"healthy\",\"backend\":\"fineract\",\"businessDate\":\"{date}\",\"answeredDateTime\":\""));
        Assert.That(process.Output.Contains(bank.Password, StringComparison.Ordinal), Is.False, "the host wrote Fineract's password");
    }
}
