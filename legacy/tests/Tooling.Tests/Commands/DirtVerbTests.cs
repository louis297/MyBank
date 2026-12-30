namespace MyBank.Legacy.Tooling.Tests;

/// <summary>MG6 R31: the verb <c>dirt</c>.</summary>
public sealed class DirtVerbTests : CommandFixture
{
    [Test]
    public async Task Dirt_writes_the_list_of_the_bank_it_is_told_as_at_that_date_and_asks_nothing()
    {
        var exit = await Run("dirt", "2026-12-05", "migration");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Output.ToString(), Does.Contain("same-person C0"));
        Assert.That(Output.ToString(), Is.EqualTo(DirtyDataList.Of(BankInput.Migration, new DateOnly(2026, 12, 5)).Text));
        Assert.That(Error.ToString(), Is.Empty);
        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(Network.Sent, Is.Empty);
        Assert.That(Directory.Exists(Path.GetDirectoryName(StorePath)), Is.False);
    }

    [TestCase("dirt")]
    [TestCase("dirt 2026-10-31 migration")]
    [TestCase("dirt 5/12/2026 migration")]
    [TestCase("dirt 2026-12-05 migration extra")]
    public async Task Wrong_arguments_exit_with_2_and_the_usage_names_dirt(string arguments)
    {
        var exit = await Run(arguments.Split(' '));

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain("dirt <business date>"));
        Assert.That(Output.ToString(), Is.Empty);
        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(Network.Sent, Is.Empty);
    }
}
