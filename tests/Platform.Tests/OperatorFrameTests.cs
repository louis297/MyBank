using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyBank.Platform.Tests.Support;
using static MyBank.Platform.Tests.Support.OperatorResponses;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R53, R57, R59 and R60: what the operator frame answers, a fault, "try again later", and the log.</summary>
public class OperatorFrameTests
{
    [Test]
    public async Task A_route_answers_200_as_json_with_no_store_and_no_contract_version()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.GetAsync("/operator/test/things");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        HasFrameHeaders(response);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.TryGetProperty("operatorName", out _), Is.True);
    }

    [TestCase("/operator/test/nothing")]
    [TestCase("/operator")]
    [TestCase("/operator/")]
    public async Task A_path_that_is_no_route_answers_404_unknown_route(string path)
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.GetAsync(path);

        await IsError(response, HttpStatusCode.NotFound, "unknownRoute");
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task A_method_the_path_does_not_have_answers_405_with_the_methods_it_has()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.PutAsync("/operator/test/things", new StringContent("{}", Encoding.UTF8, "application/json"));

        await IsError(response, HttpStatusCode.MethodNotAllowed, "unknownRoute");
        Assert.That(response.Content.Headers.Allow, Is.EquivalentTo(new[] { "GET", "POST" }));
    }

    [Test]
    public async Task An_operator_path_in_capitals_is_answered_by_the_frame()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.GetAsync("/OPERATOR/test/things");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_path_that_is_no_operator_path_answers_404_with_no_body()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.GetAsync("/things");

        await IsEmpty404(response);
    }

    [Test]
    public async Task A_fault_answers_500_internal_error_with_nothing_of_the_exception_and_logs_it_once_with_the_trace_id()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.GetAsync("/operator/test/faults");

        var body = await IsError(response, HttpStatusCode.InternalServerError, "internalError");
        var text = body.GetRawText();
        Assert.That(text, Does.Not.Contain(OperatorProgram.FaultText).And.Not.Contain("InvalidOperationException"));
        var errors = program.Logs.Entries.Where(entry => entry.Level == LogLevel.Error).ToList();
        Assert.That(errors, Has.Count.EqualTo(1));
        Assert.That(errors[0].Exception?.Message, Is.EqualTo(OperatorProgram.FaultText));
        Assert.That(errors[0].Message, Does.Contain(body.GetProperty("traceId").GetString()));
    }

    [Test]
    public async Task A_client_that_ends_its_request_while_the_route_is_at_work_is_logged_once_and_is_no_fault()
    {
        await using var program = await OperatorProgram.Start();
        using var patience = new CancellationTokenSource();

        var asked = program.Client.GetAsync("/operator/test/slow-things", patience.Token);
        await program.AtWork.WaitAsync(TimeSpan.FromSeconds(10));
        await patience.CancelAsync();
        Assert.That(async () => await asked, Throws.InstanceOf<OperationCanceledException>());

        List<CapturedLogs.Entry> said = [];
        for (var attempt = 0; attempt < 50 && said.Count == 0; attempt++)
        {
            await Task.Delay(100);
            said = [.. program.Logs.Entries.Where(entry => entry.Category.StartsWith("MyBank.", StringComparison.Ordinal) && entry.Message.Contains("/operator/test/slow-things", StringComparison.Ordinal))];
        }

        Assert.That(said.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Information }), string.Join("\n", said));
        Assert.That(said[0].Message, Does.Contain("ana").And.Contain("GET").And.Match("[0-9a-f]{32}").And.Not.Contain("200"));
        Assert.That(said[0].Exception, Is.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task Try_again_later_answers_503_unavailable()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.PostAsync("/operator/test/busy", new StringContent("{}", Encoding.UTF8, "application/json"));

        await IsError(response, HttpStatusCode.ServiceUnavailable, "unavailable");
    }

    /// <summary>CH5 R24.</summary>
    [Test]
    public async Task A_request_id_that_was_reused_answers_409_with_no_detail()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.PostAsync("/operator/test/reused", new StringContent("{}", Encoding.UTF8, "application/json"));

        var body = await IsError(response, HttpStatusCode.Conflict, "requestIdReused");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
    }

    [Test]
    public async Task Every_request_is_logged_once_with_its_method_path_status_and_trace_id_and_never_its_body()
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.PostAsync("/operator/test/things", new StringContent("{\"name\": \"Te Whānau\"}", Encoding.UTF8, "application/json"));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var entries = program.Logs.Entries.Where(entry => entry.Category.Contains("Operator", StringComparison.Ordinal) && entry.Level == LogLevel.Information).ToList();
        Assert.That(entries, Has.Count.EqualTo(1));
        Assert.That(entries[0].Message, Does.Contain("POST").And.Contain("/operator/test/things").And.Contain("200").And.Match("[0-9a-f]{32}"));
        Assert.That(program.Logs.Entries.Select(entry => entry.Message), Has.None.Contain("Te Whānau"));
    }

    [Test]
    public async Task A_request_with_a_well_formed_traceparent_keeps_its_trace_id()
    {
        await using var program = await OperatorProgram.Start();
        var traceId = ActivityTraceId.CreateRandom().ToHexString();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/operator/test/nothing");
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-01");

        using var response = await program.Client.SendAsync(request);

        var body = await IsError(response, HttpStatusCode.NotFound, "unknownRoute");
        Assert.That(body.GetProperty("traceId").GetString(), Is.EqualTo(traceId));
    }
}
