using Microsoft.Data.SqlClient;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>
/// SK3 R1, R2 and R5: the start-up check looks at the connection strings before it connects to anything. Every
/// connection string here names a server that does not exist.
/// </summary>
public sealed class StartupCheckConfigurationTests
{
    private const string Nowhere = "nowhere.invalid";
    private const string Password = "NotARealPassword1";

    [TestCase("Core")]
    [TestCase("Channels")]
    [TestCase("Payments")]
    public async Task Without_a_module_connection_string_the_configuration_is_wrong_and_the_problem_names_its_variable(string missing)
    {
        var strings = ThreeGood();
        strings.Remove(missing);

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain($"ConnectionStrings__{missing}"));
        Assert.That(outcome.ExitCode, Is.EqualTo(2));
    }

    [TestCase("Core", "")]
    [TestCase("Channels", " ")]
    [TestCase("Payments", null)]
    public async Task An_empty_module_connection_string_counts_as_missing(string name, string? value)
    {
        var strings = ThreeGood();
        strings[name] = value;

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain($"ConnectionStrings__{name}"));
    }

    [Test]
    public async Task A_value_that_cannot_be_read_as_a_connection_string_is_a_problem_that_does_not_repeat_the_value()
    {
        const string unreadable = "this=is;not a connection string at all";
        var strings = ThreeGood();
        strings["Channels"] = unreadable;

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain("ConnectionStrings__Channels"));
        Assert.That(outcome.Problems[0], Does.Not.Contain(unreadable).And.Not.Contain("not a connection string at all"));
    }

    [TestCase("mybank_channels")]
    [TestCase("mybank_owner")]
    public async Task Core_naming_another_user_is_a_problem(string user)
    {
        var strings = ThreeGood();
        strings["Core"] = Module(user);

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain("ConnectionStrings__Core").And.Contain("mybank_core"));
    }

    [Test]
    public async Task A_connection_string_with_no_password_is_a_problem()
    {
        var strings = ThreeGood();
        strings["Payments"] = Module("mybank_payments", password: null);

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain("ConnectionStrings__Payments").And.Contain("password"));
    }

    [Test]
    public async Task Three_connection_strings_that_name_two_databases_are_a_problem()
    {
        var strings = ThreeGood();
        strings["Channels"] = Module("mybank_channels", database: "OtherBank");

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain("database"));
    }

    [TestCase("master")]
    [TestCase("TempDB")]
    public async Task A_system_database_is_a_problem(string database)
    {
        var strings = new Dictionary<string, string?>
        {
            ["Core"] = Module("mybank_core", database: database),
            ["Channels"] = Module("mybank_channels", database: database),
            ["Payments"] = Module("mybank_payments", database: database),
        };

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain(database));
    }

    [TestCase("Owner")]
    [TestCase("Admin")]
    [TestCase("owner")]
    public async Task A_connection_string_named_for_the_owner_or_the_administrator_is_a_problem_that_names_it(string name)
    {
        var strings = ThreeGood();
        strings[name] = Module("mybank_owner");

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain($"ConnectionStrings__{name}"));
    }

    [Test]
    public async Task A_connection_string_of_another_name_is_not_looked_at()
    {
        var strings = ThreeGood();
        strings["Reporting"] = "this is not a connection string";

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.Not.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.None.Contain("Reporting"));
    }

    [Test]
    public async Task Three_things_wrong_at_once_give_three_problems()
    {
        var strings = ThreeGood();
        strings.Remove("Core");
        strings["Channels"] = Module("mybank_channels", password: null);
        strings["Admin"] = Module("sa");

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Has.Count.EqualTo(3));
        Assert.That(outcome.Problems, Has.Some.Contain("ConnectionStrings__Core"));
        Assert.That(outcome.Problems, Has.Some.Contain("ConnectionStrings__Channels"));
        Assert.That(outcome.Problems, Has.Some.Contain("ConnectionStrings__Admin"));
    }

    [Test]
    public async Task No_problem_holds_a_password_or_a_connection_string()
    {
        var strings = new Dictionary<string, string?>
        {
            ["Core"] = Module("mybank_channels"),
            ["Channels"] = Module("mybank_channels", database: "master"),
            ["Payments"] = "not a connection string " + Password,
            ["Owner"] = Module("mybank_owner"),
        };

        var outcome = await Check(strings);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.ConfigurationWrong));
        Assert.That(outcome.Problems, Is.Not.Empty);
        foreach (var problem in outcome.Problems)
        {
            Assert.That(problem, Does.Not.Contain(Password).And.Not.Contain(Nowhere));
        }
    }

    /// <summary>MG5 R4: the migration tool composes the module core and no other.</summary>
    [TestCase(null)]
    [TestCase("not a connection string")]
    [TestCase("Server=tcp:nowhere.invalid,1433;Database=MyBank;User ID=mybank_channels;Password=NotARealPassword1")]
    [TestCase("Server=tcp:nowhere.invalid,1433;Database=MyBank;User ID=mybank_core")]
    [TestCase("Server=tcp:nowhere.invalid,1433;Database=master;User ID=mybank_core;Password=NotARealPassword1")]
    public async Task For_the_core_alone_a_connection_string_that_is_not_its_own_is_the_one_problem(string? core)
    {
        var outcome = await StartupCheck.RunAsCoreAsync(core, ScriptSet.Carried);

        Assert.That((outcome.Result, outcome.Problems.Count), Is.EqualTo((StartupCheckResult.ConfigurationWrong, 1)));
        Assert.That(outcome.Problems[0], Does.Not.Contain(Password).And.Not.Contain("Channels").And.Not.Contain("Payments"));
    }

    private static Task<StartupCheckOutcome> Check(Dictionary<string, string?> strings) =>
        StartupCheck.RunAsync(strings, ScriptSet.Carried);

    private static Dictionary<string, string?> ThreeGood() => new()
    {
        ["Core"] = Module("mybank_core"),
        ["Channels"] = Module("mybank_channels"),
        ["Payments"] = Module("mybank_payments"),
    };

    private static string Module(string user, string? password = Password, string database = "MyBank")
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = $"tcp:{Nowhere},1433",
            InitialCatalog = database,
            UserID = user,
            ConnectTimeout = 2,
            TrustServerCertificate = true,
        };
        if (password is not null)
        {
            builder.Password = password;
        }

        return builder.ConnectionString;
    }
}
