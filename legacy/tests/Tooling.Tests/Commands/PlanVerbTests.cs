namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG3 R20: the verb <c>plan</c>.</summary>
public sealed class PlanVerbTests : CommandFixture
{
    [Test]
    public async Task Plan_2026_11_01_writes_the_text_of_that_plan_asks_nothing_and_exits_with_0()
    {
        var exit = await Run("plan", "2026-11-01");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Output.ToString(), Is.EqualTo(Generator.PlanOf(BankInput.Default, new DateOnly(2026, 11, 1)).Text));
        Assert.That(Error.ToString(), Is.Empty);
        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(Network.Sent, Is.Empty);
        Assert.That(Directory.Exists(Path.GetDirectoryName(StorePath)), Is.False);
    }

    [TestCase("plan")]
    [TestCase("plan 2026-10-31")]
    [TestCase("plan 1/11/2026")]
    [TestCase("plan 2026-11-01 extra")]
    public async Task Wrong_arguments_exit_with_2_and_the_usage_names_plan_and_book(string arguments)
    {
        var exit = await Run(arguments.Split(' '));

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain("plan <business date>").And.Contain("book"));
        Assert.That(Output.ToString(), Is.Empty);
        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(Network.Sent, Is.Empty);
    }
}
