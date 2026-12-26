using System.Net;
using System.Text.Json;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Platform.Operator;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R26: the route that reads a run, in the operator frame. Ana is the operator.</summary>
public sealed class OperatorRouteTests : EodFixture
{
    private const string Runs = "/operator/core/eod-runs";

    [Test]
    public async Task It_gives_a_run_that_has_not_begun_one_that_is_under_way_and_one_that_has_ended()
    {
        await InFastForward("NZD");
        var (counting, posting, failing, after) = (new CountingStep(), await Posting(), new FailingStep(), new CountingStep("after"));
        Eod.Steps.IEodStep[] steps = [counting, posting, failing, after];
        await using var program = await OperatorRouteProgram.Start(Database.Core, RunReading(steps), Clock);

        await Answers(program, "2027-03-01", """{"outcome":"found","businessDate":"2027-03-01","run":"notBegun","steps":[]}""");

        counting.Meanwhile = () =>
        {
            Clock.Advance(TimeSpan.FromMinutes(1));
            return Task.CompletedTask;
        };
        Assert.That(await Run(First, steps), Is.EqualTo(Stopped("fail", StoppedReason.Failed)));
        const string ThatEnded =
            """{"step":"count","state":"ended","begunDateTime":"2027-03-01T02:00:00Z","endedDateTime":"2027-03-01T02:01:00Z","counted":7},{"step":"post","state":"ended","begunDateTime":"2027-03-01T02:01:00Z","endedDateTime":"2027-03-01T02:01:00Z","counted":3}""";
        await Answers(
            program,
            "2027-03-01",
            $$"""{"outcome":"found","businessDate":"2027-03-01","run":"underWay","closingSinceDateTime":"2027-03-01T02:00:00Z","steps":[{{ThatEnded}},{"step":"fail","state":"begun","begunDateTime":"2027-03-01T02:01:00Z"},{"step":"after","state":"notBegun"}]}""");

        (failing.Passes, counting.Meanwhile) = (true, null);
        Assert.That(await Run(First, steps), Is.EqualTo(Closed(Day(2))));
        await Answers(
            program,
            "2027-03-01",
            $$"""{"outcome":"found","businessDate":"2027-03-01","run":"ended","closingSinceDateTime":"2027-03-01T02:00:00Z","closedDateTime":"2027-03-01T02:01:00Z","steps":[{{ThatEnded}},{"step":"fail","state":"ended","begunDateTime":"2027-03-01T02:01:00Z","endedDateTime":"2027-03-01T02:01:00Z","counted":0},{"step":"after","state":"ended","begunDateTime":"2027-03-01T02:01:00Z","endedDateTime":"2027-03-01T02:01:00Z","counted":7}]}""");
    }

    [Test]
    public async Task A_date_that_the_core_does_not_have_is_unknown()
    {
        await InFastForward();
        await using var program = await OperatorRouteProgram.Start(Database.Core, RunReading(), Clock);

        await Answers(program, "2027-03-02", """{"outcome":"unknownBusinessDate"}""");
    }

    [Test]
    public async Task Text_that_is_no_date_answers_400_and_no_good_credential_401()
    {
        await InFastForward();
        await using var program = await OperatorRouteProgram.Start(Database.Core, RunReading(), Clock);

        foreach (var date in new[] { "2027-03-1", "2027-02-30", "today" })
        {
            var (status, body) = await program.Get($"{Runs}/{date}");
            Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), body);
            using var error = JsonDocument.Parse(body);
            Assert.That(error.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
            Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain("'businessDate'"));
        }

        program.Client.DefaultRequestHeaders.Authorization = new("Bearer", "another0123456789abcdefghijklmnopqrs");
        Assert.That((await program.Get($"{Runs}/2027-03-01")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task The_table_has_the_read_of_a_run_and_no_table_of_the_new_core_has_a_path_that_names_a_step()
    {
        await Empty();
        Assert.That(OperatorRoutes.Table.Select(route => $"{route.Method} {route.Path}"), Is.EqualTo(new[] { $"GET {Runs}/{{businessDate}}" }));

        IReadOnlyList<OperatorRoute> all =
        [
            .. Core.Ledger.OperatorRoutes.Table, .. Core.Products.OperatorRoutes.Table, .. Core.Accounts.OperatorRoutes.Table, .. Interest.OperatorRoutes.Table,
            .. OperatorRoutes.Table,
        ];
        Assert.That(all, Has.Count.GreaterThan(30));
        foreach (var step in OfTheHosts().Select(step => step.Name.Value).Append("step"))
        {
            Assert.That(all.Select(route => route.Path.Replace("-", string.Empty, StringComparison.Ordinal)), Has.None.Contains(step).IgnoreCase, step);
        }

        Assert.That(all.Where(route => route.Method == "POST").Select(route => route.Path), Has.None.Contains("accrual"), "no request makes an accrual (PE2 R33)");
        Assert.That(all.Where(route => route.Method == "POST").Select(route => route.Path), Has.None.Contains("adjust"), "no request makes an interest adjustment (PE6 R27)");
        Assert.That(all.Where(route => route.Method == "POST").Select(route => route.Path), Has.None.Contains("withh"), "no request withholds a tax (PE4 R25)");
        Assert.That(
            all.SelectMany(route => route.Fields).Select(field => field.Name).Where(name => name.Contains("tax", StringComparison.OrdinalIgnoreCase)).Distinct(),
            Is.EquivalentTo(new[] { "taxPayableGlAccountNumber", "taxNumber" }), "no request names the amount of a tax (PE4 R25)");
        foreach (var word in new[] { "limit", "protect", "scheme", "dcs", "flat" })
        {
            Assert.That(
                all.SelectMany(route => route.Fields.Select(field => field.Name).Append(route.Path)), Has.None.Contains(word).IgnoreCase,
                "no request names a limit or a protection rule (PE7 R10)");
        }
    }

    private static async Task Answers(OperatorRouteProgram program, string date, string body) => Assert.That(await program.Get($"{Runs}/{date}"), Is.EqualTo((HttpStatusCode.OK, body)));
}
