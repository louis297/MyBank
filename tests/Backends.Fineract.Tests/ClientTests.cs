using System.Net;
using System.Net.Sockets;
using MyBank.Backends.Fineract.Tests.Support;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R7 to R9: a request, and how a response is read.</summary>
public sealed class ClientTests : AdapterFixture
{
    [Test]
    public async Task A_request_goes_to_a_path_below_the_base_address_with_the_tenant_and_the_credential()
    {
        Handler.ThenCanned(200, Canned.BusinessDate);

        var answer = await Answer("/businessdate", "a=1");

        Assert.That(answer?.Body.GetArrayLength(), Is.EqualTo(2));
        // The headers are the fixture's to assert, when the test ends.
        Assert.That(Handler.Sent.Select(request => request.Url), Is.EqualTo(new[] { "http://fineract.test/api/v1/businessdate?a=1" }));
    }

    [Test]
    public async Task No_response_within_30_seconds_is_no_answer_and_the_request_is_not_sent_again()
    {
        var standIn = await StartStandIn();
        standIn.GiveNoResponse();

        var asked = ReasonOf(ClientOf(standIn.BaseAddress), "/businessdate", "a=1");
        await Until(() => standIn.Requests.Count == 1 || asked.IsCompleted);
        Time.Advance(TimeSpan.FromSeconds(29.9));
        await Task.Delay(200);
        Assert.That(asked.IsCompleted, Is.False, "before 30 seconds");
        Time.Advance(TimeSpan.FromSeconds(0.1));

        var reason = await asked;
        Assert.That(reason, Does.Contain("GET /businessdate").And.Contain("no answer"));
        AssertClean(reason!);
        Assert.That(standIn.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_connection_that_is_refused_or_cut_is_no_answer_at_once()
    {
        var standIn = await StartStandIn();
        standIn.GoAway();
        int closed;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            closed = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        foreach (var address in new[] { new Uri($"http://127.0.0.1:{closed}/api"), standIn.BaseAddress })
        {
            var reason = await ReasonOf(ClientOf(address), "/businessdate", string.Empty);
            Assert.That(reason, Does.Contain("GET /businessdate").And.Contain("no answer"));
            AssertClean(reason!);
        }

        Assert.That(standIn.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_call_that_is_cancelled_is_cancelled_and_not_unreachable()
    {
        var standIn = await StartStandIn();
        standIn.GiveNoResponse();
        using var stop = new CancellationTokenSource();

        var asked = ClientOf(standIn.BaseAddress).Get("/businessdate", string.Empty, stop.Token);
        await Until(() => standIn.Requests.Count == 1 || asked.IsCompleted);
        await stop.CancelAsync();

        Assert.That(async () => await asked, Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task The_status_401_is_the_credential_refused()
    {
        Handler.ThenCanned(401, Canned.WrongPassword);

        var reason = await ReasonOf(CannedClient(), "/businessdate", string.Empty);

        Assert.That(reason, Does.Contain("GET /businessdate").And.Contain("401").And.Contain("credential was refused"));
        AssertClean(reason!);
    }

    [TestCase(400, "{\"timestamp\":\"x\",\"status\":400,\"error\":\"Bad Request\"}")]
    [TestCase(500, "{\"timestamp\":\"x\",\"status\":500,\"error\":\"Internal Server Error\"}")]
    [TestCase(500, "{\"userMessageGlobalisationCode\":\"error.msg.x\"}")]
    [TestCase(302, "")]
    [TestCase(404, "[]")]
    [TestCase(404, "{\"userMessageGlobalisationCode\":7}")]
    [TestCase(200, "<html>")]
    [TestCase(200, "")]
    [TestCase(200, "{\"a\":1")]
    public async Task Any_other_response_is_unusable_and_the_reason_names_the_status(int status, string body)
    {
        Handler.Then(status, body);

        var reason = await ReasonOf(CannedClient(), "/businessdate", "a=1");

        Assert.That(reason, Does.Contain("GET /businessdate").And.Contain("unusable").And.Contain(status.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        AssertClean(reason!);
    }

    [Test]
    public async Task A_tenant_Fineract_does_not_have_is_unusable()
    {
        Handler.ThenCanned(400, Canned.UnknownTenant);

        Assert.That(await ReasonOf(CannedClient(), "/businessdate", string.Empty), Does.Contain("unusable").And.Contain("400"));
    }

    [Test]
    public async Task A_refusal_keeps_its_status_its_error_code_and_those_of_its_entries_and_no_text()
    {
        Handler.ThenCanned(404, Canned.UnknownAccount);

        FineractResponse.Refusal? refusal = null;
        try
        {
            refusal = await CannedClient().Get("/savingsaccounts/external-id/99-0001-0099999-000", string.Empty, CancellationToken.None) as FineractResponse.Refusal;
        }
        catch (UnreachableException)
        {
        }

        Assert.That(refusal, Is.Not.Null);
        Assert.That((refusal!.Status, refusal.Code), Is.EqualTo((404, "error.msg.resource.not.found")));
        Assert.That(refusal.EntryCodes, Is.EqualTo(new[] { "error.msg.saving.account.id.invalid" }));
        var reason = refusal.Unreachable().Message;
        Assert.That(reason, Does.Contain("GET /savingsaccounts/external-id/99-0001-0099999-000").And.Contain("404").And.Contain("error.msg.resource.not.found").And.Contain("error.msg.saving.account.id.invalid"));
        AssertClean(reason);
    }

    private async Task<FineractResponse.Answer?> Answer(string path, string query)
    {
        try
        {
            return await CannedClient().Get(path, query, CancellationToken.None) as FineractResponse.Answer;
        }
        catch (UnreachableException)
        {
            return null;
        }
    }

    /// <summary>The reason a read is unreachable for, or null when it is not.</summary>
    private static async Task<string?> ReasonOf(FineractClient client, string path, string query)
    {
        try
        {
            await client.Get(path, query, CancellationToken.None);
            return null;
        }
        catch (UnreachableException unreachable)
        {
            return unreachable.Message;
        }
    }
}
