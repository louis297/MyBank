using Microsoft.Extensions.Configuration;
using MyBank.Platform.Operator;
using MyBank.Platform.Tests.Support;
using static MyBank.Platform.Tests.Support.OperatorResponses;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R54 and R55: the operator listener, and which address serves what.</summary>
public class OperatorListenerTests
{
    [TestCase(null)]
    [TestCase("http://127.0.0.1:14412")]
    [TestCase("http://localhost:14412")]
    [TestCase("http://0.0.0.0:14412")]
    public void A_url_in_its_form_is_no_problem(string? url)
    {
        Assert.That(OperatorListener.Check(Configuration(url, "http://127.0.0.1:14410")), Is.Empty);
    }

    [TestCase("https://127.0.0.1:14412")]
    [TestCase("http://127.0.0.1")]
    [TestCase("http://127.0.0.1:0")]
    [TestCase("http://127.0.0.1:65536")]
    [TestCase("http://127.0.0.1:14412/operator")]
    [TestCase("14412")]
    [TestCase("http://127.0.0.1:14412;http://127.0.0.1:14413")]
    public void A_url_outside_its_form_is_a_problem_that_names_the_variable(string url)
    {
        Assert.That(OperatorListener.Check(Configuration(url, "http://127.0.0.1:14410")), Has.Exactly(1).Contains("Operator__Url"));
    }

    [TestCase("http://127.0.0.1:14410")]
    [TestCase("http://localhost:14410")]
    public void A_port_that_an_address_of_the_outward_contract_has_is_a_problem(string url)
    {
        Assert.That(OperatorListener.Check(Configuration(url, "http://127.0.0.1:14410")), Has.Exactly(1).Contains("Operator__Url"));
    }

    [TestCase("/operator/test/things")]
    [TestCase("/operator/test/nothing")]
    public async Task At_the_other_address_an_operator_path_answers_404_with_no_body_with_a_credential_and_without(string path)
    {
        await using var program = await OperatorProgram.Start();
        using var anonymous = new HttpClient { BaseAddress = program.OtherAddress };

        await IsEmpty404(await program.Other.GetAsync(path));
        await IsEmpty404(await anonymous.GetAsync(path));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task At_the_operator_listener_a_path_that_is_no_operator_path_answers_404_with_no_body()
    {
        await using var program = await OperatorProgram.Start();

        await IsEmpty404(await program.Client.GetAsync("/v1/accounts"));
    }

    private static IConfiguration Configuration(string? url, string urls)
    {
        var values = new Dictionary<string, string?> { ["ASPNETCORE_URLS"] = urls };
        if (url is not null)
        {
            values[OperatorListener.UrlKey] = url;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
