using System.Net;
using System.Text.Json;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>What the tests of the operator routes share: the program that answers them, and what an answer is. Ana is the operator.</summary>
public abstract class OperatorRouteFixture : RestraintFixture
{
    private OperatorRouteProgram? _program;

    protected OperatorRouteProgram Program => _program ?? throw new InvalidOperationException("The test started no program.");

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
        }
    }

    protected async Task Start() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);

    /// <summary>A new posting reference, as an operator makes one up.</summary>
    protected static string NewOperatorReference() => $"OP-{Guid.NewGuid():N}";

    /// <summary>Has every request from now on come with a credential that is nobody's.</summary>
    protected void WithNoGoodCredential() => Program.Client.DefaultRequestHeaders.Authorization = new("Bearer", "another0123456789abcdefghijklmnopqrs");

    protected static async Task Answers(Task<(HttpStatusCode Status, string Body)> request, string body) => Assert.That(await request, Is.EqualTo((HttpStatusCode.OK, body)));

    protected static void AssertInvalid((HttpStatusCode Status, string Body) answer, string named)
    {
        AssertError(answer, HttpStatusCode.BadRequest, "invalidRequest");
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
    }

    protected static void AssertError((HttpStatusCode Status, string Body) answer, HttpStatusCode status, string kind)
    {
        Assert.That(answer.Status, Is.EqualTo(status), answer.Body);
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("kind").GetString(), Is.EqualTo(kind));
    }
}
