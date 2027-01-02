using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R2: what the script does with its arguments. A script that is told something wrong reads nothing, calls nothing and writes nothing.</summary>
public sealed class MockRunCommandTests : MockRunFixture
{
    [TestCase]
    [TestCase("")]
    [TestCase("a folder", "from=")]
    [TestCase("a folder", "from=transform")]
    [TestCase("a folder", "from=extract profile")]
    [TestCase("a folder", "reset")]
    [TestCase("a folder", "from=reset", "again")]
    [TestCase("from=load")]
    [TestCase("from=load", "from=load")]
    public async Task Wrong_arguments_give_the_usage_and_nothing_is_called(params string[] arguments)
    {
        var said = await RunWith(arguments);

        Assert.That(said.Exit, Is.EqualTo(2));
        Assert.That(said.Output, Is.Empty);
        Assert.That(said.Error, Does.Contain("./mock-run.sh <folder> [from=<part>]"));
        foreach (var part in Parts)
        {
            Assert.That(said.Error, Does.Contain(part));
        }

        Assert.That(Tools.Calls, Is.Empty);
        Assert.That(Directory.EnumerateDirectories(Place).Select(Path.GetFileName), Is.EquivalentTo(new[] { "config", "system", "tools" }), "no folder is made");
    }

    [Test]
    public async Task A_folder_that_has_the_name_of_such_a_word_is_named_by_its_path()
    {
        var said = await RunWith(["./from=load"]);

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Path.Combine(Place, "from=load", "reconciliation.txt"), Does.Exist);
    }
}
