using System.Security.Cryptography;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R3, R9 and R15: the build, and the four parts of a mock run that read the legacy bank and write files.</summary>
public sealed class MockRunLegacySideTests : MockRunFixture
{
    private static readonly string[] LegacySide = ["report", "extract", "profile", "package"];

    [Test]
    public async Task The_parts_are_called_one_after_the_other_once_both_solutions_are_built()
    {
        await Run();

        Assert.That(Tools.Calls.Where(call => call.Tool == "dotnet").Select(call => call.Key).Take(6), Is.EqualTo(new[] { "build-bank", "build-legacy", "report", "extract", "profile", "package" }));
        Assert.That(Tools.Events().Select(its => its.Event).Chunk(2), Is.All.EqualTo(new[] { "begin", "end" }), "no call begins before the one before it ended");
    }

    [Test]
    public async Task Each_command_is_run_at_the_root_of_the_repository_and_without_a_build()
    {
        await Run();

        var verbs = LegacySide.Select(Tools.The).ToList();
        Assert.That(Tools.Calls.Select(call => call.Folder), Is.All.EqualTo(Root));
        Assert.That(verbs.Select(call => call.Arguments[0]), Is.All.EqualTo("run"));
        Assert.That(verbs.Select(call => call.Arguments), Is.All.Contains("--no-build"));
        Assert.That(verbs.Select(call => call.Arguments[Array.IndexOf(call.Arguments, "--project") + 1]), Is.EqualTo(new[] { "legacy/src/Tooling", "src/Migration", "src/Migration", "src/Migration" }));
        Assert.That(Tools.The("build-bank").Arguments[..2], Is.EqualTo(new[] { "build", "MyBank.slnx" }));
        Assert.That(Tools.The("build-legacy").Arguments[..2], Is.EqualTo(new[] { "build", "legacy/MyBank.Legacy.slnx" }));
    }

    [Test]
    public async Task Each_command_is_given_the_files_of_the_folder()
    {
        await Run();

        Assert.That(LegacySide.Select(part => Tools.The(part).AfterTheDashes), Is.EqualTo(new[]
        {
            new[] { "report" },
            ["extract", $"{Folder}/extract"],
            ["profile", $"{Folder}/extract", $"{Folder}/profile.txt"],
            ["package", $"{Folder}/extract", $"{Folder}/control-report.txt", "1", $"{Folder}/package"],
        }));
    }

    [Test]
    public async Task The_control_report_goes_to_its_file_alone_and_its_SHA_256_is_said()
    {
        Tools.On("report", "echo 'a figure of the report'");

        var said = await Run();

        Assert.That(Written("control-report.txt"), Is.EqualTo("report says what it did\na figure of the report\n"));
        Assert.That(ModeOf(Path.Combine(Folder, "control-report.txt")), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
        Assert.That(Written("mock-run.log"), Does.Not.Contain("a figure of the report"));
        Assert.That(said.Output, Does.Not.Contain("a figure of the report"));
        var line = $"control-report {Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(Folder, "control-report.txt"))))}";
        Assert.That(said.OutputLines, Has.One.EqualTo(line));
        Assert.That(Log, Has.One.EqualTo(line));
    }

    [Test]
    public async Task A_run_that_makes_no_report_says_nothing_of_one_and_does_not_build_the_legacy_tooling()
    {
        Holds("control-report.txt");

        var said = await Run("from=extract");

        Assert.That(said.Output, Does.Contain("part extract 0").And.Not.Contain("control-report"));
        Assert.That(Tools.Keys, Has.Member("build-bank").And.No.Member("build-legacy").And.No.Member("report"));
    }

    [Test]
    public async Task The_extract_is_given_the_settings_of_the_local_legacy_bank()
    {
        await Run();

        Assert.That(Tools.The("extract").Variables, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["Fineract__BaseUrl"] = "http://127.0.0.1:14480/fineract-provider/api/v1",
            ["Fineract__Tenant"] = "default",
            ["Fineract__User"] = "mifos",
            ["Fineract__Password"] = StoredPassword,
        }));
    }

    /// <summary>R6: the control report is always made of the local legacy bank, so an extract of another Fineract would be held to the figures of this one.</summary>
    [Test]
    public async Task The_extract_is_of_the_local_legacy_bank_whatever_the_script_was_given()
    {
        Variables["Fineract__BaseUrl"] = "http://127.0.0.1:15000/api";
        Variables["Fineract__Tenant"] = "another";
        Variables["Fineract__User"] = "somebody";
        Variables["Fineract__Password"] = "given to the script";

        await Run();

        Assert.That(Tools.The("extract").Variables, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["Fineract__BaseUrl"] = "http://127.0.0.1:14480/fineract-provider/api/v1",
            ["Fineract__Tenant"] = "default",
            ["Fineract__User"] = "mifos",
            ["Fineract__Password"] = StoredPassword,
        }));
    }

    [Test]
    public async Task No_other_command_of_the_legacy_side_is_given_a_setting()
    {
        foreach (var name in new[]
        {
            "Fineract__BaseUrl", "Fineract__Tenant", "Fineract__User", "Fineract__Password", "ConnectionStrings__Admin", "ConnectionStrings__Owner", "ConnectionStrings__Core",
            "Bank__TimeZone", "Core__Eod__StartTime", "Migration__TransitAccounts__NZD",
        })
        {
            Variables[name] = "of whoever runs the script";
        }

        await Run();

        var others = Tools.Calls.TakeWhile(call => call.Key != "package").Append(Tools.The("package")).Where(call => call.Key != "extract");
        Assert.That(others.Select(call => call.Variables), Is.All.Empty);
        Assert.That(Tools.The("extract").Variables.Keys, Is.All.StartsWith("Fineract__"));
    }
}
