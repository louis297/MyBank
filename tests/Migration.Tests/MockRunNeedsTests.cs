using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R5: what a mock run looks for before its first part. It names every lack, and has then called nothing but <c>aspire</c> and <c>curl</c>.</summary>
public sealed class MockRunNeedsTests : MockRunFixture
{
    [TestCase("dotnet")]
    [TestCase("aspire")]
    [TestCase("curl")]
    public async Task A_command_that_the_machine_lacks_is_named(string command)
    {
        Tools.Without(command);

        Assert.That(await Lacks(), Is.EqualTo(new[] { $"There is no {command} on the PATH." }));
    }

    [TestCase("bank-api", "http://127.0.0.1:14410")]
    [TestCase("bank-worker", "http://127.0.0.1:14411")]
    public async Task A_host_that_does_not_run_is_named(string host, string address)
    {
        Tools.On($"alive-{host}", "code=000");

        var lacks = await Lacks();

        Assert.That(lacks, Has.Length.EqualTo(1));
        Assert.That(lacks[0], Does.StartWith($"{host} does not answer at {address}/alive"));
    }

    [Test]
    public async Task A_host_that_answers_something_else_does_not_run()
    {
        Tools.On("alive-bank-api", "code=503");

        Assert.That(await Lacks(), Has.Length.EqualTo(1).And.One.StartsWith("bank-api does not answer"));
    }

    [TestCase("sqlserver-sa-password")]
    [TestCase("mybank-owner-password")]
    [TestCase("mybank-core-password")]
    [TestCase("mybank-channels-password")]
    [TestCase("mybank-payments-password")]
    [TestCase("operator-credential-local")]
    public async Task A_secret_of_the_local_run_that_has_no_value_is_named(string secret)
    {
        Tools.WithoutSecret(secret);

        var lacks = await Lacks();

        Assert.That(lacks, Has.Length.EqualTo(1));
        Assert.That(lacks[0], Does.Contain($"Parameters:{secret}"));
    }

    [Test]
    public async Task The_password_of_Fineracts_user_is_looked_for([Values] bool storeWithoutIt)
    {
        Variables["XDG_CONFIG_HOME"] = Path.Combine(Place, "elsewhere");
        if (storeWithoutIt)
        {
            var store = Directory.CreateDirectory(Path.Combine(Place, "elsewhere", "mybank-legacy")).FullName;
            await File.WriteAllTextAsync(Path.Combine(store, "passwords.json"), """{"database":"another"}""");
        }

        var lacks = await Lacks();

        Assert.That(lacks, Has.Length.EqualTo(1));
        Assert.That(lacks[0], Does.Contain("password of Fineract's user").And.Contain(Path.Combine(Place, "elsewhere", "mybank-legacy", "passwords.json")));
    }

    [Test]
    public async Task The_password_store_is_found_under_the_home_folder()
    {
        Variables.Remove("XDG_CONFIG_HOME");
        Directory.Move(Path.Combine(Place, "config"), Path.Combine(Place, ".config"));

        var said = await Run();

        Assert.That(said.Exit, Is.Zero, said.Error);
    }

    /// <summary>R9: the password of another Fineract is of no use, and the variable does not say which Fineract it is of.</summary>
    [Test]
    public async Task A_password_that_is_given_is_not_taken_in_the_place_of_the_store()
    {
        Variables["XDG_CONFIG_HOME"] = Path.Combine(Place, "elsewhere");
        Variables["Fineract__Password"] = "given";

        Assert.That(await Lacks(), Has.Length.EqualTo(1).And.All.Contains("password of Fineract's user").And.None.Contains("Fineract__Password"));
    }

    [Test]
    public async Task A_run_that_makes_no_extract_needs_no_password_of_Fineract()
    {
        Variables["XDG_CONFIG_HOME"] = Path.Combine(Place, "elsewhere");
        Holds("package");

        var said = await Run("from=load");

        Assert.That(said.Exit, Is.Zero, said.Error);
    }

    [Test]
    public async Task Every_lack_is_listed()
    {
        Holds("mock-run.log");
        Tools.On("alive-bank-api", "code=000");
        Tools.WithoutSecret("operator-credential-local");

        var lacks = await Lacks();

        Assert.That(lacks, Has.Length.EqualTo(3));
        Assert.That(lacks[0], Does.Contain("is not empty"));
        Assert.That(lacks[1], Does.Contain("bank-api"));
        Assert.That(lacks[2], Does.Contain("Parameters:operator-credential-local"));
    }

    [Test]
    public async Task It_looks_with_aspire_and_with_two_reads_and_sends_no_credential()
    {
        Tools.WithoutSecret("operator-credential-local");

        await Lacks();

        var reads = Tools.Calls.Where(call => call.Tool == "curl").ToList();
        Assert.That(reads.Select(read => $"{read.Method} {read.Url}"), Is.EqualTo(new[] { "GET http://127.0.0.1:14410/alive", "GET http://127.0.0.1:14411/alive" }));
        Assert.That(reads.Select(read => read.Credential), Is.All.Empty);
        var secrets = Tools.Calls.Where(call => call.Tool == "aspire").ToList();
        Assert.That(secrets.Select(call => call.Arguments[..2]), Is.All.EqualTo(new[] { "secret", "get" }));
        Assert.That(secrets.Select(call => call.Arguments[3..]), Is.All.EqualTo(new[] { "--apphost", "src/AppHost" }));
        Assert.That(secrets.Select(call => call.Folder), Is.All.EqualTo(Root));
    }

    /// <summary>Runs the script, which is refused, and gives the lines that say why.</summary>
    private async Task<string[]> Lacks()
    {
        var said = await Run();

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.Output, Is.Empty);
        Assert.That(Tools.Calls.Where(call => call.Tool == "dotnet"), Is.Empty);
        return said.ErrorLines;
    }
}
