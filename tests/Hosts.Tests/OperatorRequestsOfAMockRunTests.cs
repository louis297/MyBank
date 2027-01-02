using System.Net;
using System.Text;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>
/// MG7 R11, R12 and R18: the requests by which mock-run.sh makes the reference data, sent to the real routes of a core that has nothing. Migration.Tests holds the script to
/// the same file, and there a stand-in gives the answers.
/// </summary>
public sealed class OperatorRequestsOfAMockRunTests
{
    /// <summary>What the script takes from each route for a thing that is there as it was asked for: made by this request, or by an earlier one.</summary>
    private static readonly Dictionary<string, (string First, string Again)> Outcomes = new()
    {
        ["first-business-date"] = ("set", "alreadySet"),
        ["ledger-currencies"] = ("kept", "alreadyKept"),
        ["gl-accounts"] = ("opened", "alreadyOpen"),
        ["products"] = ("opened", "alreadyOpen"),
    };

    [Test]
    public async Task Each_is_answered_with_the_outcome_that_the_script_goes_on_with_and_so_is_each_of_them_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = Listener(operatorPort);
        var requests = (await File.ReadAllLinesAsync(Path.Combine(TestContext.CurrentContext.TestDirectory, "OperatorRequests", "of-a-mock-run.txt")))
            .Select(line => line.Split(' ', 2)).Select(fields => (Route: fields[0], Body: fields[1])).ToList();
        Assert.That(requests.Select(request => request.Route).Distinct(), Is.EquivalentTo(Outcomes.Keys));

        foreach (var again in new[] { false, true })
        {
            foreach (var (route, body) in requests)
            {
                using var content = new StringContent(body, Encoding.UTF8, "application/json");
                using var response = await listener.PostAsync($"/operator/core/{route}", content);
                var answer = await response.Content.ReadAsStringAsync();
                Assert.That(
                    (response.StatusCode, response.StatusCode == HttpStatusCode.OK ? Text(answer, "outcome") : answer),
                    Is.EqualTo((HttpStatusCode.OK, again ? Outcomes[route].Again : Outcomes[route].First)), $"{route} {body}");
            }
        }
    }
}
