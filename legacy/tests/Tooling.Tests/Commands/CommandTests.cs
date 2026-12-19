namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R19 to R21, R27, R28: the command, <c>stop</c> and <c>remove</c>.</summary>
public sealed class CommandTests : CommandFixture
{
    [TestCase(new string[0], "verb")]
    [TestCase(new[] { "launch" }, "launch")]
    [TestCase(new[] { "backup" }, "folder")]
    [TestCase(new[] { "restore" }, "folder")]
    [TestCase(new[] { "stop", "now" }, "now")]
    [TestCase(new[] { "backup", "/tmp/a", "/tmp/b" }, "/tmp/b")]
    public async Task Wrong_arguments_exit_with_2_name_what_is_wrong_and_do_nothing(string[] arguments, string named)
    {
        var exit = await Run(arguments);

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain(named));
        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(Network.Sent, Is.Empty);
        Assert.That(Directory.Exists(Path.GetDirectoryName(StorePath)), Is.False);
    }

    [TestCase("stop")]
    [TestCase("remove")]
    public async Task When_Docker_cannot_be_started_the_command_says_so_and_exits_with_1(string verb)
    {
        Docker.Missing = true;

        var exit = await Run(verb);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("Docker is missing"));
    }

    [TestCase("stop")]
    [TestCase("remove")]
    public async Task Stop_and_remove_with_no_password_store_exit_with_0_and_make_no_store(string verb)
    {
        var exit = await Run(verb);

        Assert.That(exit, Is.EqualTo(Command.Done));
        Assert.That(File.Exists(StorePath), Is.False);
        Assert.That(Docker.Calls, Is.Not.Empty);
    }

    [Test]
    public async Task Every_call_hands_Compose_the_compose_file_of_the_legacy_folder()
    {
        await Run("stop");

        var call = Docker.Calls.Single();
        Assert.That(call.Arguments.Take(3), Is.EqualTo(new[] { "compose", "-f", Path.Combine(LegacyFolder, "compose.yaml") }));
    }

    [Test]
    public async Task Stop_asks_Compose_to_stop_the_services_and_to_remove_nothing()
    {
        var database = Store.Get(PasswordName.Database);

        var exit = await Run("stop");

        Assert.That(exit, Is.EqualTo(Command.Done));
        Assert.That(Docker.ComposeCalls, Is.EqualTo(new[] { "stop" }));
        Assert.That(Docker.Calls.Single().Environment["MYBANK_LEGACY_DB_PASSWORD"], Is.EqualTo(database));
        Assert.That(OutputLines, Has.Length.EqualTo(1));
    }

    [Test]
    public async Task Remove_asks_Compose_to_remove_the_containers_with_the_volume_and_keeps_the_store()
    {
        Store.Get(PasswordName.Database);
        Store.Get(PasswordName.Api);
        var before = File.ReadAllText(StorePath);

        var exit = await Run("remove");

        Assert.That(exit, Is.EqualTo(Command.Done));
        Assert.That(Docker.ComposeCalls, Is.EqualTo(new[] { "down --volumes" }));
        Assert.That(File.ReadAllText(StorePath), Is.EqualTo(before));
        Assert.That(OutputLines, Has.Length.EqualTo(1));
    }

    [TestCase("stop")]
    [TestCase("remove")]
    public async Task When_Compose_fails_the_command_exits_with_1_and_repeats_what_Compose_wrote(string verb)
    {
        Docker.Respond = _ => FakeDocker.Fails("Cannot connect to the Docker daemon at unix:///var/run/docker.sock.");

        var exit = await Run(verb);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("Cannot connect to the Docker daemon at unix:///var/run/docker.sock."));
    }
}
