using System.Net;
using MyBank.Channels.Tests.Support;

namespace MyBank.Channels.Tests;

/// <summary>CH1 R18 and R21: a path that is no route, and a method that the path does not have.</summary>
public sealed class UnknownRouteTests
{
    [Test]
    public async Task A_path_that_is_no_route_answers_404_unknown_route_with_the_members_of_an_error_and_no_other()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/nothing");

        var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownRoute");
        Assert.That(body.EnumerateObject().Select(member => member.Name), Is.EquivalentTo(new[] { "status", "kind", "title", "traceId" }));
    }

    [TestCase("/v1")]
    [TestCase("/v1/")]
    [TestCase("/v2/things")]
    [TestCase("/v0/things")]
    [TestCase("/v10/things")]
    public async Task A_contract_path_that_is_no_route_answers_404_unknown_route(string path)
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync(path);

        await Responses.IsError(response, HttpStatusCode.NotFound, "unknownRoute");
    }

    [Test]
    public async Task A_method_that_the_path_does_not_have_answers_405_with_the_methods_it_has()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.PutAsync("/v1/things", null);

        await Responses.IsError(response, HttpStatusCode.MethodNotAllowed, "unknownRoute");
        Assert.That(response.Content.Headers.Allow, Is.EquivalentTo(new[] { "GET", "POST" }));
    }

    [Test]
    public async Task A_post_to_a_path_that_has_only_get_answers_405_with_get_alone()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.PostAsync("/v1/things/7", null);

        await Responses.IsError(response, HttpStatusCode.MethodNotAllowed, "unknownRoute");
        Assert.That(response.Content.Headers.Allow, Is.EquivalentTo(new[] { "GET" }));
    }

    [Test]
    public async Task A_delete_of_a_path_that_is_no_route_answers_404()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.DeleteAsync("/v1/nothing");

        await Responses.IsError(response, HttpStatusCode.NotFound, "unknownRoute");
    }
}
