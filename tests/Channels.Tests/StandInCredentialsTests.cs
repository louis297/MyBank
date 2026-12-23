using Microsoft.Extensions.Configuration;

namespace MyBank.Channels.Tests;

/// <summary>CH1 R20: the check of the stand-in credentials in the configuration.</summary>
public sealed class StandInCredentialsTests
{
    private const string Good = "abcdefghijklmnopqrstuvwxyz012345";

    [Test]
    public void One_credential_local_with_32_letters_and_digits_gives_no_problem() =>
        Assert.That(Check(("local", Good)), Is.Empty);

    [Test]
    public void A_secret_of_128_characters_with_the_four_marks_gives_no_problem() =>
        Assert.That(Check(("local", "-._~" + new string('a', 124))), Is.Empty);

    [Test]
    public void No_credential_gives_no_problem() => Assert.That(Check(), Is.Empty);

    [TestCase(31)]
    [TestCase(129)]
    public void A_secret_of_the_wrong_length_is_a_problem_that_names_the_variable_and_not_the_secret(int length)
    {
        var secret = new string('s', length);

        AssertOneProblem(Check(("local", secret)), "Channels__StandInCredentials__local", secret);
    }

    [TestCase("abcdefghijklmnop qrstuvwxyz0123456")]
    [TestCase("abcdefghijklmnop/qrstuvwxyz0123456")]
    public void A_secret_with_a_character_outside_its_form_is_a_problem_that_names_the_variable_and_not_the_secret(string secret) =>
        AssertOneProblem(Check(("local", secret)), "Channels__StandInCredentials__local", secret);

    [Test]
    public void An_empty_secret_is_a_problem_that_names_the_variable() =>
        AssertOneProblem(Check(("local", string.Empty)), "Channels__StandInCredentials__local", null);

    [Test]
    public void A_name_of_36_characters_is_a_problem()
    {
        var name = new string('n', 36);

        AssertOneProblem(Check((name, Good)), $"Channels__StandInCredentials__{name}", Good);
    }

    [Test]
    public void A_name_with_a_space_is_a_problem() =>
        AssertOneProblem(Check(("the local", Good)), "Channels__StandInCredentials__the local", Good);

    [Test]
    public void Two_names_with_one_secret_are_a_problem_that_names_both()
    {
        var problems = Check(("first", Good), ("second", Good));

        AssertOneProblem(problems, "Channels__StandInCredentials__first", Good);
        Assert.That(problems[0], Does.Contain("Channels__StandInCredentials__second"));
    }

    [Test]
    public void Three_things_wrong_give_three_problems()
    {
        var problems = Check(("short", "s"), ("the local", Good), ("slash", "abcdefghijklmnop/qrstuvwxyz0123456"));

        Assert.That(problems, Has.Count.EqualTo(3), string.Join("\n", problems));
    }

    internal static Dictionary<string, string?> Configuration((string Name, string Secret)[] credentials) =>
        credentials.ToDictionary(credential => $"Channels:StandInCredentials:{credential.Name}", credential => (string?)credential.Secret);

    private static IReadOnlyList<string> Check(params (string Name, string Secret)[] credentials) =>
        StandInCredentials.Check(new ConfigurationBuilder().AddInMemoryCollection(Configuration(credentials)).Build());

    private static void AssertOneProblem(IReadOnlyList<string> problems, string variable, string? secret)
    {
        Assert.That(problems, Has.Count.EqualTo(1), string.Join("\n", problems));
        Assert.That(problems[0], Does.Contain(variable));
        if (secret is not null)
        {
            Assert.That(problems[0], Does.Not.Contain(secret));
        }
    }

    [Test]
    public void A_stand_in_secret_that_is_also_an_operator_secret_is_a_problem_that_names_both_variables()
    {
        const string secret = "shared0123456789abcdefghijklmnopqrs";
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Channels:StandInCredentials:local"] = secret,
                ["Operator:Credentials:ana"] = secret,
            })
            .Build();

        var problems = StandInCredentials.Check(configuration);

        Assert.That(problems, Has.Count.EqualTo(1));
        Assert.That(problems[0], Does.Contain("Channels__StandInCredentials__local").And.Contain("Operator__Credentials__ana").And.Not.Contain(secret));
    }
}
