using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R22, R25, R26: <c>start</c>, the credential, and a second start.</summary>
public sealed class StartCredentialTests : LegacyBankFixture
{
    private const string ImageCredential = "password";
    private const string BaseAddress = "http://127.0.0.1:14480/fineract-provider/api/v1";

    [Test]
    public async Task A_first_start_exits_with_0_and_its_last_line_is_the_base_address()
    {
        var exit = await RunStart();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(OutputLines.Last(), Is.EqualTo(BaseAddress));
        Assert.That(Docker.ComposeCalls, Is.EqualTo(new[] { StartDb, ListDatabases, CreateTenants, CreateDefault, StartFineract }));
    }

    [Test]
    public async Task When_the_stores_password_holds_no_user_is_listed_or_changed()
    {
        var exit = await RunStart();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(ApiRequests, Is.EqualTo(new[] { "POST /authentication" }));
        var signIn = JsonNode.Parse(Network.Sent.Last().Body!)!;
        Assert.That(signIn["username"]!.GetValue<string>(), Is.EqualTo("mifos"));
        Assert.That(signIn["password"]!.GetValue<string>(), Is.EqualTo(Store.Find(PasswordName.Api)));
    }

    [Test]
    public async Task The_images_passwords_are_replaced_mifos_last_and_then_the_stores_password_is_seen_to_hold()
    {
        var mifos = ImageCredential;
        SignIn = password => password == mifos;
        PutUser = id =>
        {
            if (id == 1)
            {
                mifos = JsonNode.Parse(Network.Sent.Last().Body!)!["password"]!.GetValue<string>();
            }

            return CannedHandler.CannedResponse(200, "user-password-changed");
        };

        var exit = await RunStart();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(ApiRequests, Is.EqualTo(new[]
        {
            "POST /authentication", "POST /authentication", "GET /users", "PUT /users/3", "PUT /users/2", "PUT /users/1", "POST /authentication",
        }));

        var api = Store.Find(PasswordName.Api)!;
        var database = Store.Find(PasswordName.Database)!;
        var puts = Network.Sent.Where(sent => sent.Method == "PUT").Select(sent => JsonNode.Parse(sent.Body!)!).ToList();
        var made = puts.Take(2).Select(body => body["password"]!.GetValue<string>()).ToList();
        Secrets.AddRange(made);
        Assert.That(puts.Select(body => body["repeatPassword"]!.GetValue<string>()), Is.EqualTo(puts.Select(body => body["password"]!.GetValue<string>())));
        Assert.That(made, Has.All.Match("^[A-Za-z][A-Za-z0-9-]{23}$"));
        Assert.That(made.Select(password => Regex.IsMatch(password, "[A-Z]") && Regex.IsMatch(password, "[a-z]") && Regex.IsMatch(password, "[0-9]") && password.Contains('-')), Is.All.True);
        Assert.That(made[0], Is.Not.EqualTo(made[1]));
        Assert.That(made, Has.None.EqualTo(api).And.None.EqualTo(database));
        Assert.That(puts[2]["password"]!.GetValue<string>(), Is.EqualTo(api));

        var imageAuthorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("mifos:" + ImageCredential));
        Assert.That(Network.Sent.Where(sent => sent.Method is "GET" or "PUT" && sent.Uri.ToString() != HealthUri).Select(sent => sent.Header("Authorization")),
            Is.All.EqualTo(imageAuthorization));
    }

    [Test]
    public async Task Stopped_in_the_middle_the_command_exits_with_1_and_mifos_is_not_changed()
    {
        SignIn = password => password == ImageCredential;
        PutUser = id => id == 3
            ? CannedHandler.CannedResponse(500, "invalid-request-body")
            : CannedHandler.CannedResponse(200, "user-password-changed");

        var exit = await RunStart();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(ApiRequests, Has.None.EqualTo("PUT /users/1"));
        Secrets.AddRange(Network.Sent.Where(sent => sent.Method == "PUT").Select(sent => JsonNode.Parse(sent.Body!)!["password"]!.GetValue<string>()));
    }

    [Test]
    public async Task An_answer_the_tooling_cannot_read_makes_the_command_exit_with_1_and_say_why_in_one_line()
    {
        // LG1 R19: a verb that fails exits with 1, whatever the failure; here Fineract lists its users as an object.
        SignIn = password => password == ImageCredential;
        ListUsers = () => CannedHandler.Response(200, Encoding.UTF8.GetBytes("{\"users\":[]}"));

        int? exit = null;
        Exception? escaped = null;
        try
        {
            exit = await RunStart();
        }
        catch (Exception exception)
        {
            escaped = exception;
        }

        Assert.That(escaped, Is.Null, "The command let an exception out instead of exiting with 1.");
        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString().TrimEnd().Split('\n'), Has.Length.EqualTo(1).And.All.Contains("start"));
        Assert.That(ApiRequests, Has.None.StartsWith("PUT /users"));
    }

    [Test]
    public async Task When_Fineract_refuses_both_passwords_the_command_exits_with_1_names_remove_and_lists_no_user()
    {
        SignIn = _ => false;

        var exit = await RunStart();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("another password store").And.Contain("remove"));
        Assert.That(ApiRequests, Is.EqualTo(new[] { "POST /authentication", "POST /authentication" }));
    }

    [Test]
    public async Task A_second_start_changes_nothing_and_says_so()
    {
        Store.Get(PasswordName.Database);
        Store.Get(PasswordName.Api);
        var before = File.ReadAllText(StorePath);
        Databases.AddRange(["fineract_tenants", "fineract_default"]);

        var exit = await RunStart();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(OutputLines, Is.EqualTo(new[] { "Nothing was changed.", BaseAddress }));
        Assert.That(File.ReadAllText(StorePath), Is.EqualTo(before));
        Assert.That(Docker.ComposeCalls, Has.None.Contains("createdb"));
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public async Task A_first_start_writes_a_line_for_each_thing_it_did()
    {
        await RunStart();

        Assert.That(OutputLines, Has.Length.EqualTo(5));
        Assert.That(Written, Does.Not.Contain(CannedKey));
    }
}
