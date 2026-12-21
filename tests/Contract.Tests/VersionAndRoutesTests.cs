using System.Text.Json.Nodes;
using MyBank.Channels;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R16, R25 and R28: the landed version in code, and the routes against the description.</summary>
public sealed class VersionAndRoutesTests
{
    private static readonly string Root = RepositoryRoot.Find();

    [Test]
    public void The_landed_version_in_channels_is_the_landed_version_of_the_table() =>
        Assert.That(VersionTable.Landed(Root, 1), Is.EqualTo(ContractVersion.Landed));

    [Test]
    public void With_ch1_the_route_table_is_empty_and_the_description_has_no_operation()
    {
        Assert.That(RouteTable.Routes, Is.Empty);
        Assert.That(Operation.All(RealDescription()), Is.Empty);
    }

    [Test]
    public void The_real_routes_agree_with_the_real_description()
    {
        var landedIsDescribed = VersionTable.Landed(Root, 1) == VersionTable.Described(Root, 1);

        Assert.That(RouteCheck.Run(RouteTable.Routes.Select(route => (route.Method, route.Path)), RealDescription(), landedIsDescribed), Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void A_route_with_no_such_operation_is_a_failure_that_names_the_route(bool landedIsDescribed)
    {
        var failures = RouteCheck.Run([("GET", "/v1/things")], MadeUpDescription(), landedIsDescribed);

        Assert.That(failures, Has.Some.Contains("GET /v1/things"));
    }

    [Test]
    public void An_operation_with_no_route_is_a_failure_when_the_landed_version_is_the_described_one()
    {
        var failures = RouteCheck.Run([], MadeUpDescription(("get", "/v1/things")), landedIsDescribed: true);

        Assert.That(failures, Has.Some.Contains("GET /v1/things"));
    }

    [Test]
    public void An_operation_with_no_route_is_no_failure_while_the_description_is_ahead()
    {
        var failures = RouteCheck.Run([], MadeUpDescription(("get", "/v1/things")), landedIsDescribed: false);

        Assert.That(failures, Is.Empty);
    }

    [Test]
    public void A_route_and_an_operation_that_agree_are_no_failure()
    {
        var failures = RouteCheck.Run([("GET", "/v1/things")], MadeUpDescription(("get", "/v1/things")), landedIsDescribed: true);

        Assert.That(failures, Is.Empty);
    }

    [Test]
    public void A_post_route_against_a_get_operation_of_the_path_is_a_failure()
    {
        var failures = RouteCheck.Run([("POST", "/v1/things")], MadeUpDescription(("get", "/v1/things")), landedIsDescribed: false);

        Assert.That(failures, Has.Some.Contains("POST /v1/things"));
    }

    private static JsonObject RealDescription() => Tests.Description.Read(Root, ContractPaths.Description(1)).Json!;

    private static JsonObject MadeUpDescription(params (string Method, string Path)[] operations)
    {
        var paths = new JsonObject();
        foreach (var (method, path) in operations)
        {
            var item = paths[path] as JsonObject ?? [];
            item[method] = new JsonObject { ["operationId"] = $"{method}Things" };
            paths[path] = item;
        }

        return new JsonObject { ["paths"] = paths };
    }
}
