using System.Net;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>How the tests of the hosts wait for an answer of /health.</summary>
public sealed class HostProcessTests
{
    [Test]
    public async Task A_check_that_is_as_expected_is_waited_for_until_the_whole_answer_is_200_too()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), Variables.Of(database));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        // The first answer is 503: channels:feeds has no answer of the store within its 5 seconds, as on a busy machine.
        Task<(HttpStatusCode Status, string Body)>? asked = null;
        await Feeds.WhileUnreadable(database, async () =>
        {
            asked = process.HealthOnce(DatabaseCoreIsHealthy);
            while (!asked.IsCompleted && !FeedsCheckFailed(process))
            {
                await Task.Delay(100);
            }
        });
        var (status, body) = await asked!;

        Assert.That(FeedsCheckFailed(process), Is.True, process.Output);
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
    }

    private static bool DatabaseCoreIsHealthy(JsonElement health) =>
        health.GetProperty("checks")[0].GetProperty("status").GetString() == "healthy";

    private static bool FeedsCheckFailed(HostProcess process) => process.Output.Contains("Health check channels:feeds", StringComparison.Ordinal);
}
