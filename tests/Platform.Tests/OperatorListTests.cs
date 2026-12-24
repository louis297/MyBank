using System.Collections.Concurrent;
using System.Net;
using System.Text;
using MyBank.Platform.Operator;
using MyBank.Platform.Tests.Support;
using static MyBank.Platform.Tests.Support.OperatorResponses;

namespace MyBank.Platform.Tests;

/// <summary>
/// CL3 R2: a list as a field of an operator route's body. The frame checks that it is a list, and the route reads what is in it.
/// </summary>
public class OperatorListTests
{
    [TestCase("[]")]
    [TestCase("[1]")]
    [TestCase("[{\"a\": 1}, \"b\"]")]
    public async Task A_list_reaches_the_route_with_its_items(string list)
    {
        var lists = new ConcurrentQueue<string>();
        await using var program = await Program(lists);

        using var response = await program.Client.PostAsync("/operator/test/lists", Json($"{{\"items\": {list}}}"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(lists, Is.EqualTo(new[] { list }));
    }

    [TestCase("{\"items\": \"a\"}")]
    [TestCase("{\"items\": 1}")]
    [TestCase("{\"items\": {\"a\": 1}}")]
    [TestCase("{\"items\": null}")]
    [TestCase("{}")]
    public async Task Anything_else_in_its_place_answers_400_names_the_field_and_the_route_is_not_called(string body) =>
        await IsRefused(body, "items");

    [Test]
    public async Task A_list_in_the_place_of_a_string_answers_400() => await IsRefused("{\"items\": [], \"name\": [\"a\"]}", "name");

    [Test]
    public async Task The_detail_says_that_the_field_is_a_list()
    {
        await using var program = await Program([]);

        using var response = await program.Client.PostAsync("/operator/test/lists", Json("{\"items\": {}}"));

        var error = await IsError(response, HttpStatusCode.BadRequest, "invalidRequest", withDetail: true);
        Assert.That(error.GetProperty("detail").GetString(), Is.EqualTo("The field 'items' is a list."));
    }

    private static async Task IsRefused(string body, string named)
    {
        await using var program = await Program([]);

        using var response = await program.Client.PostAsync("/operator/test/lists", Json(body));

        var error = await IsError(response, HttpStatusCode.BadRequest, "invalidRequest", withDetail: true);
        Assert.That(error.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    /// <summary>
    /// A program with one route, whose body has a list that must be there and a string that may be left out. It keeps each list that
    /// it is given.
    /// </summary>
    private static Task<OperatorProgram> Program(ConcurrentQueue<string> lists) => OperatorProgram.Start(made: called =>
    [
        new("POST", "/operator/test/lists", [new("items", true, OperatorFieldType.List), new("name", false, OperatorFieldType.String)], (request, _) =>
        {
            called();
            lists.Enqueue($"[{string.Join(", ", request.Fields["items"].EnumerateArray().Select(item => item.GetRawText()))}]");
            return Task.FromResult<OperatorAnswer>(new OperatorAnswer.Result(new { read = true }));
        }),
    ]);

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");
}
