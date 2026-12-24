using MyBank.Hosts.Tests.Support;

namespace MyBank.Hosts.Tests;

/// <summary>
/// CL1 R28: the settings of the new core. In every test the database server does not exist: a problem is found before anything is
/// connected and ends the host with 2, and where there is none the host ends with 1, for the database.
/// </summary>
[TestFixture("bank-api")]
[TestFixture("bank-worker")]
public sealed class LedgerSettingsTests(string host)
{
    [TestCase("Bank__TimeZone", null)]
    [TestCase("Bank__TimeZone", "")]
    [TestCase("Bank__TimeZone", "Pacific/Nowhere")]
    [TestCase("Core__Eod__StartTime", "24:00")]
    [TestCase("Core__Eod__StartTime", "midnight")]
    public async Task With_a_setting_it_cannot_read_a_host_exits_with_2_and_names_the_variable(string variable, string? text)
    {
        var (exitCode, output) = await Run(variable, text);

        Assert.That(exitCode, Is.EqualTo(2), output);
        Assert.That(Problems(output), Has.Count.EqualTo(1).And.All.Contain(variable + ":"), output);
    }

    [TestCase("00:00:00")]
    [TestCase("01:00:01")]
    [TestCase("soon")]
    public async Task The_interval_of_EOD_is_read_by_bank_worker_alone(string text)
    {
        var (exitCode, output) = await Run("Core__Eod__Interval", text);

        Assert.That(exitCode, Is.EqualTo(host == "bank-worker" ? 2 : 1), output);
        Assert.That(output, host == "bank-worker" ? Does.Contain("Core__Eod__Interval:") : Does.Not.Contain("Core__Eod__Interval"));
    }

    [Test]
    public async Task A_start_time_of_the_form_is_no_problem()
    {
        var (exitCode, output) = await Run("Core__Eod__StartTime", "23:59");

        Assert.That(exitCode, Is.EqualTo(1), output);
        Assert.That(Problems(output), Is.Empty, output);
    }

    private async Task<(int ExitCode, string Output)> Run(string variable, string? text)
    {
        var variables = Variables.Nowhere();
        variables.Remove(variable);
        if (text is not null)
        {
            variables[variable] = text;
        }

        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), variables);
        var exitCode = await process.WaitForExit();
        Assert.That(process.EverAnswered, Is.False);
        return (exitCode, process.Output);
    }

    private static List<string> Problems(string output) =>
        [.. output.Split('\n').Where(line => line.Contains("crit:", StringComparison.Ordinal) && line.Contains("__", StringComparison.Ordinal))];
}
