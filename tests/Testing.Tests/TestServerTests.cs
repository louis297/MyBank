using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>SK2 R23, R24, and R27 for a container: the test server.</summary>
public sealed class TestServerTests
{
    [Test]
    public void The_image_file_names_the_pinned_image_on_one_line_and_Testing_reads_it()
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot.Find(), "database", "sqlserver-image"));

        Assert.That(text.TrimEnd('\n').Split('\n'), Is.EqualTo(new[] { "mcr.microsoft.com/mssql/server:2022-latest" }));
        Assert.That(TestServer.ImageName, Is.EqualTo("mcr.microsoft.com/mssql/server:2022-latest"));
    }

    [Test]
    public void No_value_and_an_empty_value_start_a_container_and_a_connection_string_does_not()
    {
        Assert.That(TestServer.StartsContainer(null), Is.True);
        Assert.That(TestServer.StartsContainer(string.Empty), Is.True);
        Assert.That(TestServer.StartsContainer("Server=127.0.0.1,14330;User ID=sa;Password=x"), Is.False);
    }

    [Test]
    public async Task A_connection_string_as_the_value_is_the_server_and_no_container_is_started()
    {
        var run = await TestRun.Server();

        await using var server = await TestServer.StartAsync(run.AdministratorConnectionString, TestServer.AnswerLimit);

        Assert.That(server.ContainerId, Is.Null);
        Assert.That(server.AdministratorConnectionString, Is.EqualTo(run.AdministratorConnectionString));
        Assert.That(await Sql.Scalar(server.AdministratorConnectionString, "SELECT 1"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_container_runs_the_pinned_image_with_its_memory_limit_answers_and_is_gone_when_ended()
    {
        var run = await TestRun.Server();
        if (run.ContainerId is { } runContainer)
        {
            // The run's own server is a container: look at it, and leave it to the end of the run.
            await AssertContainer(runContainer, run.AdministratorConnectionString);
            return;
        }

        var server = await TestServer.StartAsync(string.Empty, TestServer.AnswerLimit);
        var containerId = server.ContainerId;
        try
        {
            Assert.That(containerId, Is.Not.Null);
            await AssertContainer(containerId!, server.AdministratorConnectionString);
        }
        finally
        {
            await server.DisposeAsync();
        }

        Assert.That(await DockerCli.Inspect(containerId!), Is.Null, "the container is gone");
    }

    [Test]
    public async Task A_server_that_does_not_answer_within_the_limit_is_a_failure_that_says_so_and_holds_no_password()
    {
        const string password = "Pass'word]Secret1";
        var connectionString = $"Server=127.0.0.1,1;User ID=sa;Password=\"{password}\";Connect Timeout=1;Encrypt=False";

        var failure = await Assert.ThrowsAsync<TestServerException>(
            () => TestServer.StartAsync(connectionString, TimeSpan.FromSeconds(3)));

        Assert.That(failure!.Message, Does.Contain("did not answer within 3 seconds"));
        Assert.That(failure.ToString(), Does.Not.Contain(password));
        Assert.That(failure.ToString(), Does.Not.Contain("Server=127.0.0.1,1"));
    }

    private static async Task AssertContainer(string containerId, string administratorConnectionString)
    {
        var facts = await DockerCli.Inspect(containerId);

        Assert.That(facts, Is.Not.Null);
        Assert.That(facts!.Image, Is.EqualTo(TestServer.ImageName));
        Assert.That(facts.Environment, Does.Contain("MSSQL_MEMORY_LIMIT_MB=4096"));
        Assert.That(await Sql.Scalar(administratorConnectionString, "SELECT 1"), Is.EqualTo(1));
    }
}
