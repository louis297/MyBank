using MyBank.FineractStandIn;

namespace MyBank.Migration.Tests;

/// <summary>MG4 R5 and MG2 R1: what the command does with its arguments. A command that is told something wrong asks nothing of Fineract.</summary>
public sealed class CommandTests
{
    [TestCase("Give a verb.")]
    [TestCase("There is no verb load.", "load")]
    [TestCase("There is no verb Extract.", "Extract", "folder")]
    [TestCase("The verb extract needs a folder.", "extract")]
    [TestCase("One argument too many: second.", "extract", "first", "second")]
    [TestCase("The verb profile needs the folder of an extract and a file.", "profile")]
    [TestCase("The verb profile needs the folder of an extract and a file.", "profile", "first")]
    [TestCase("One argument too many: third.", "profile", "first", "second", "third")]
    public async Task Wrong_arguments_exit_with_2_and_the_verbs_are_written_to_standard_error(string why, params string[] arguments)
    {
        await using var bank = await StandIn.Start();
        var variables = new Dictionary<string, string?>
        {
            ["Fineract__BaseUrl"] = bank.BaseAddress.AbsoluteUri,
            ["Fineract__Tenant"] = bank.Tenant,
            ["Fineract__User"] = bank.User,
            ["Fineract__Password"] = bank.Password,
        };
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await Command.Run(arguments, variables.GetValueOrDefault, output, error, TimeProvider.System);

        Assert.That(exit, Is.EqualTo(2));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain(why).And.Contain("extract <folder>").And.Contain("profile <extract> <file>"));
        Assert.That(bank.Requests, Is.Empty);
        Assert.That(Path.Exists("first") || Path.Exists("second"), Is.False);
    }

    [Test]
    public async Task The_settings_of_a_verb_are_read_through_the_function_that_the_command_is_given()
    {
        var asked = new List<string>();
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await Command.Run(["extract", "folder"], name => { asked.Add(name); return null; }, output, error, TimeProvider.System);

        Assert.That(exit, Is.EqualTo(2));
        Assert.That(asked.Distinct().ToList(), Has.Count.EqualTo(4));
        Assert.That(error.ToString(), Does.Not.Contain("extract <folder>"), "the arguments were right");
    }
}
