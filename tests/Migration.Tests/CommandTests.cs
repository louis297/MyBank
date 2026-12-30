namespace MyBank.Migration.Tests;

/// <summary>MG4 R5: what the command does with its arguments.</summary>
public sealed class CommandTests
{
    [TestCase]
    [TestCase("load")]
    public async Task No_verb_and_a_verb_that_it_does_not_have_are_wrong_arguments(params string[] arguments)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await Command.Run(arguments, _ => null, output, error, TimeProvider.System);

        Assert.That(exit, Is.EqualTo(2));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.Not.Empty);
    }
}
