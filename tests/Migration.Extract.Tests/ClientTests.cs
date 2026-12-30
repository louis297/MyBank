using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R7: a request of the extract, and what each kind of response makes of it.</summary>
public sealed class ClientTests : ExtractFixture
{
    [TestCase("")]
    [TestCase("/")]
    public async Task A_request_goes_below_the_base_address_with_the_tenant_the_credential_and_what_it_accepts(string end)
    {
        Variables[BaseUrl] = Bank.BaseAddress.AbsoluteUri + end;

        await Extract();

        Assert.That(Bank.Requests, Is.Not.Empty);
        foreach (var request in Bank.Requests)
        {
            Assert.That(request.Path, Does.Match("^/[a-z]"), request.ToString());
            Assert.That(request.Headers["Fineract-Platform-TenantId"], Is.EqualTo(Bank.Tenant));
            Assert.That(request.Headers["Authorization"], Is.EqualTo("Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{Bank.User}:{Bank.Password}"))));
            Assert.That(request.Headers["Accept"], Is.EqualTo("application/json"));
        }
    }

    [Test]
    public async Task A_credential_that_is_refused_stops_the_extract()
    {
        Variables[Password] = "another-1";

        await Stops("GET /businessdate", "refused the credential");
    }

    [Test]
    public async Task The_refusals_of_a_real_Fineract_are_told_apart()
    {
        Bank.AnswerNextWith(401, Canned.Text(Canned.WrongPassword));
        await Stops("GET /businessdate", "refused the credential");

        Error.GetStringBuilder().Clear();
        Bank.AnswerNextWith(404, Canned.Text(Canned.NoSuchProduct));
        await Stops("GET /businessdate", "404", "error.msg.resource.not.found", "error.msg.savingproduct.id.invalid");
        Assert.That(Error.ToString(), Does.Not.Contain("does not exist"), "no body that Fineract sent");
    }

    [Test]
    public async Task A_refusal_stops_the_extract_with_the_path_the_status_and_the_error_codes()
    {
        Bank.AnswerNextWith(404, """
            {"httpStatusCode":"404","defaultUserMessage":"No such thing as Zoë.","userMessageGlobalisationCode":"error.msg.resource.not.found",
             "errors":[{"userMessageGlobalisationCode":"error.msg.saving.account.id.invalid","args":[{"value":"C000002"}]}]}
            """);

        await Stops("GET /businessdate", "404", "error.msg.resource.not.found", "error.msg.saving.account.id.invalid");
        Assert.That(Error.ToString(), Does.Not.Contain("Zoë").And.Not.Contain("C000002"), "no body that Fineract sent");
    }

    [TestCase(500, "<html>Zoë</html>", "500")]
    [TestCase(200, "<html>Zoë</html>", "200")]
    [TestCase(302, "", "302")]
    [TestCase(400, """{"status":400,"error":"Bad Request"}""", "400")]
    public async Task A_response_that_is_neither_an_answer_nor_a_refusal_is_unexpected(int status, string body, string named)
    {
        Bank.AnswerNextWith(status, body);

        await Stops("GET /businessdate", "unexpected", named);
        Assert.That(Error.ToString(), Does.Not.Contain("Zoë"));
    }

    [Test]
    public async Task No_response_within_60_seconds_of_the_clock_it_was_given_is_unreachable()
    {
        Bank.GiveNoResponse();

        var run = Extract();
        while (Bank.Requests.Count == 0 && !run.IsCompleted)
        {
            await Task.Delay(10);
        }

        Time.Advance(TimeSpan.FromSeconds(59));
        await Task.Delay(50);
        Assert.That(run.IsCompleted, Is.False);
        Time.Advance(TimeSpan.FromSeconds(1));

        Assert.That(await run, Is.EqualTo(1));
        Assert.That(Error.ToString(), Does.Contain("GET /businessdate").And.Contain("unreachable").And.Contain("60 seconds"));
        Assert.That(Bank.Requests, Has.Count.EqualTo(1), "it is sent once");
        AssertNoFile();
    }

    [Test]
    public async Task A_Fineract_that_is_gone_is_unreachable()
    {
        Bank.GoAway();

        await Stops("GET /businessdate", "unreachable");
    }

    [TestCaseSource(typeof(Canned), nameof(Canned.Answers))]
    public async Task Each_answer_of_a_real_Fineract_comes_to_the_extract_as_it_was_sent(string canned)
    {
        Bank.AnswerNextWith(200, Canned.Text(canned));
        using var handler = FineractClient.Sockets();
        using var client = new FineractClient(ExtractSettings.Read(Variables.GetValueOrDefault).Settings!, handler, Time);

        var answer = await client.Get(Canned.Request(canned));

        Assert.That(Bank.Requests.Select(request => request.PathAndQuery), Is.EqualTo(new[] { Canned.Request(canned) }));
        Assert.That(answer.Value.GetRawText(), Is.EqualTo(Canned.Text(canned)));
    }

    private async Task Stops(params string[] named)
    {
        var exit = await Extract();

        Assert.That(exit, Is.EqualTo(1));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }

        Assert.That(Output.ToString(), Is.Empty);
        AssertNoFile();
    }
}
