using MyBank.Hosts.Tests.Support;

namespace MyBank.Hosts.Tests;

/// <summary>
/// CH9 R1 to R3 and MG1 R4 and R5: which backend a host is given, the four settings of Fineract, and the settlement accounts of the new core. In every test the database server
/// does not exist and nothing listens at Fineract's address: a problem is found before anything is connected, and
/// where there is none the host ends with 1, for the database.
/// </summary>
[TestFixture("bank-api")]
[TestFixture("bank-worker")]
public sealed class BackendSettingsTests(string host)
{
    private const string Address = "http://127.0.0.1:9/fineract-provider/api/v1";

    [TestCase("newCore")]
    [TestCase("Fineract")]
    [TestCase(" fineract")]
    public async Task A_backend_that_the_bank_does_not_have_is_a_problem_that_lists_those_it_has(string name)
    {
        var variables = Variables.Nowhere().WithFineract(Address);
        variables["Backend__Name"] = name;

        Assert.That(await AssertProblems(variables, "Backend__Name"), Does.Contain("fineract, newcore"));
    }

    [TestCase("Fineract__BaseUrl")]
    [TestCase("Fineract__Tenant")]
    [TestCase("Fineract__User")]
    [TestCase("Fineract__Password")]
    public async Task A_setting_that_is_missing_is_a_problem(string variable)
    {
        var variables = Variables.Nowhere().WithFineract(Address);
        variables.Remove(variable);

        await AssertProblems(variables, variable);
    }

    [TestCase("Fineract__BaseUrl", "")]
    [TestCase("Fineract__BaseUrl", "127.0.0.1:14480")]
    [TestCase("Fineract__BaseUrl", "ftp://127.0.0.1/x")]
    [TestCase("Fineract__BaseUrl", "http://mifos:secret@127.0.0.1:14480/api")]
    [TestCase("Fineract__BaseUrl", "http://127.0.0.1:14480/api?x=1")]
    [TestCase("Fineract__BaseUrl", "http://127.0.0.1:14480/api#x")]
    [TestCase("Fineract__BaseUrl", "/fineract-provider/api/v1")]
    [TestCase("Fineract__Tenant", "the default")]
    [TestCase("Fineract__User", "mifos:x")]
    [TestCase("Fineract__Password", "")]
    [TestCase("Fineract__Password", "HostTest\nFineract1")]
    public async Task A_setting_outside_its_form_is_a_problem(string variable, string value)
    {
        var variables = Variables.Nowhere().WithFineract(Address);
        variables[variable] = value;

        var output = await AssertProblems(variables, variable);

        Assert.That(output, Does.Not.Contain("secret").And.Not.Contain("HostTest"));
    }

    [Test]
    public async Task Three_settings_that_are_wrong_are_three_problems()
    {
        var variables = Variables.Nowhere().WithFineract("127.0.0.1");
        variables["Fineract__Tenant"] = "the default";
        variables["Fineract__User"] = string.Empty;

        await AssertProblems(variables, "Fineract__BaseUrl", "Fineract__Tenant", "Fineract__User");
    }

    [TestCase("http://127.0.0.1:14480/fineract-provider/api/v1")]
    [TestCase("http://127.0.0.1:14480/fineract-provider/api/v1/")]
    [TestCase("https://fineract.example/api/v1")]
    public async Task An_address_in_its_form_is_no_problem(string address)
    {
        var output = await AssertNoProblem(Variables.Nowhere().WithFineract(address));

        Assert.That(output, Does.Contain($"the backend fineract at {address.TrimEnd('/')}").IgnoreCase);
    }

    [Test]
    public async Task With_the_new_core_the_settlement_accounts_are_no_problem_and_the_settings_of_Fineract_are_not_read()
    {
        var variables = Variables.Nowhere().WithFineract("127.0.0.1").WithTheNewCore(("NZD", "1010-NZD"), ("USD", "1010-USD"));

        var output = await AssertNoProblem(variables);

        Assert.That(output, Does.Contain($"{host} has the backend newcore with the settlement accounts 1010-NZD for NZD, 1010-USD for USD."));
    }

    [Test]
    public async Task The_new_core_with_no_settlement_account_is_a_problem() =>
        await AssertProblems(Variables.Nowhere().WithTheNewCore(), "NewCore__SettlementAccounts");

    [Test]
    public async Task Each_settlement_account_that_is_wrong_is_a_problem() => await AssertProblems(
        Variables.Nowhere().WithTheNewCore(("NZD", "1010-NZD"), ("XXX", "1010-NZD"), ("USD", "1010 USD")),
        "NewCore__SettlementAccounts__USD",
        "NewCore__SettlementAccounts__XXX");

    [Test]
    public async Task With_another_backend_or_with_none_the_settlement_accounts_are_not_read([Values("fineract", "")] string name)
    {
        var variables = Variables.Nowhere().WithTheNewCore(("XXX", "1010 NZD")).WithFineract(Address);
        variables["Backend__Name"] = name;

        await AssertNoProblem(variables);
    }

    [TestCase(null)]
    [TestCase("")]
    public async Task With_no_backend_the_four_settings_are_not_read(string? name)
    {
        var variables = Variables.Nowhere().WithFineract("127.0.0.1");
        variables.Remove("Backend__Name");
        if (name is not null)
        {
            variables["Backend__Name"] = name;
        }

        variables["Fineract__Tenant"] = "the default";
        variables["Fineract__User"] = "mifos:x";
        variables["Fineract__Password"] = string.Empty;

        await AssertNoProblem(variables);
    }

    [Test]
    public async Task An_interval_of_the_backend_watch_it_cannot_read_is_a_problem_with_no_backend_too()
    {
        var variables = Variables.Nowhere();
        variables["Channels__BackendWatch__Interval"] = "soon";

        await AssertProblems(variables, "Channels__BackendWatch__Interval");
    }

    [Test]
    public async Task A_limit_of_waiting_work_it_cannot_read_is_a_problem()
    {
        var variables = Variables.Nowhere();
        variables["Payments__Waiting__Limit"] = "soon";

        await AssertProblems(variables, "Payments__Waiting__Limit");
    }

    /// <summary>The host exits with 2, with one problem for each variable, and connected to nothing.</summary>
    private async Task<string> AssertProblems(IReadOnlyDictionary<string, string> variables, params string[] named)
    {
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.EverAnswered, Is.False);
        var problems = process.Output.Split('\n').Where(line => line.Contains("crit:", StringComparison.Ordinal) && line.Contains("__", StringComparison.Ordinal)).ToList();
        Assert.That(problems, Has.Count.EqualTo(named.Length), process.Output);
        foreach (var variable in named)
        {
            Assert.That(problems, Has.Exactly(1).Contains(variable + ":"), process.Output);
        }

        AssertClean(process);
        return process.Output;
    }

    private async Task<string> AssertNoProblem(IReadOnlyDictionary<string, string> variables)
    {
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(1), process.Output);
        Assert.That(process.Output, Does.Not.Contain("Backend__").And.Not.Contain("Fineract__").And.Not.Contain("NewCore__"));
        AssertClean(process);
        return process.Output;
    }

    private static void AssertClean(HostProcess process) =>
        Assert.That(process.Output, Does.Not.Contain(Variables.FineractPassword).And.Not.Contain("NotARealPassword1").And.Not.Contain("Basic "));
}
