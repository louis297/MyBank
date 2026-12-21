using System.Net;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.TestSupport.Otlp;

namespace MyBank.Channels.Tests;

/// <summary>CH1 R22 and R24: a fault, and the trace id of an error.</summary>
public sealed class FaultAndTraceTests
{
    private const string TraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

    [Test]
    public async Task A_route_that_throws_answers_500_internal_error_with_nothing_of_the_exception()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/faults");

        var body = await Responses.IsError(response, HttpStatusCode.InternalServerError, "internalError");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
        var text = body.ToString();
        Assert.That(text, Does.Not.Contain(FrameProgram.FaultText).And.Not.Contain(nameof(InvalidOperationException)).And.Not.Contain(" at "));
    }

    [Test]
    public async Task A_fault_is_logged_once_at_level_error_with_the_exception_and_the_trace_id_of_the_body()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/faults");
        var body = await Responses.IsError(response, HttpStatusCode.InternalServerError, "internalError");

        var errors = program.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).ToList();
        Assert.That(errors, Has.Count.EqualTo(1), string.Join("\n", errors));
        Assert.That(errors[0].Level, Is.EqualTo(LogLevel.Error));
        Assert.That(errors[0].Exception, Is.InstanceOf<InvalidOperationException>().With.Message.EqualTo(FrameProgram.FaultText));
        Assert.That(errors[0].Message, Does.Contain(body.GetProperty("traceId").GetString()));
    }

    [Test]
    public async Task A_route_that_throws_after_it_began_to_write_leaves_the_client_with_a_failure_and_is_logged()
    {
        await using var program = await FrameProgram.Start();

        Assert.That(
            async () => await program.Client.GetStringAsync("/v1/late-faults"),
            Throws.InstanceOf<HttpRequestException>().Or.InstanceOf<IOException>());

        var errors = await Eventually(() => program.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).ToList());
        Assert.That(errors, Has.Count.EqualTo(1), string.Join("\n", errors));
        Assert.That(errors[0].Exception, Is.InstanceOf<InvalidOperationException>());
        Assert.That(errors[0].Message, Does.Match("[0-9a-f]{32}"));
    }

    [Test]
    public async Task Two_requests_get_two_trace_ids()
    {
        await using var program = await FrameProgram.Start();

        using var first = await program.Client.GetAsync("/v1/nothing");
        using var second = await program.Client.GetAsync("/v1/nothing");

        var one = (await Responses.IsError(first, HttpStatusCode.NotFound, "unknownRoute")).GetProperty("traceId").GetString();
        var two = (await Responses.IsError(second, HttpStatusCode.NotFound, "unknownRoute")).GetProperty("traceId").GetString();
        Assert.That(one, Is.Not.EqualTo(two));
    }

    [Test]
    public async Task A_request_with_a_traceparent_keeps_its_trace_id()
    {
        await using var program = await FrameProgram.Start();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/nothing");
        request.Headers.Add("traceparent", TraceParent);

        using var response = await program.Client.SendAsync(request);

        var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownRoute");
        Assert.That(body.GetProperty("traceId").GetString(), Is.EqualTo("0af7651916cd43dd8448eb211c80319c"));
    }

    [Test]
    public async Task A_request_with_a_traceparent_that_is_not_well_formed_gets_another_trace_id()
    {
        await using var program = await FrameProgram.Start();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/nothing");
        request.Headers.TryAddWithoutValidation("traceparent", "00-0af7651916cd43dd8448eb211c80319c-not-well-formed");

        using var response = await program.Client.SendAsync(request);

        var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownRoute");
        Assert.That(body.GetProperty("traceId").GetString(), Is.Not.EqualTo("0af7651916cd43dd8448eb211c80319c"));
    }

    [Test]
    [NonParallelizable]
    public async Task The_span_sent_for_a_request_has_the_trace_id_of_its_error()
    {
        using var receiver = OtlpReceiver.Start();
        var configuration = FrameProgram.Credentials(("local", FrameProgram.Secret));
        configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = receiver.Endpoint.ToString();
        configuration["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf";
        string? traceId;
        await using (var program = await FrameProgram.Start(configuration))
        {
            using var response = await program.Client.GetAsync("/v1/nothing-here");
            traceId = (await Responses.IsError(response, HttpStatusCode.NotFound, "unknownRoute")).GetProperty("traceId").GetString();
            await program.Stop();
        }

        var spans = receiver.Spans.Where(span => span.Attributes.TryGetValue("url.path", out var path) && path == "/v1/nothing-here").ToList();
        Assert.That(spans, Has.Count.EqualTo(1));
        Assert.That(spans[0].TraceId, Is.EqualTo(traceId));
    }

    private static async Task<List<T>> Eventually<T>(Func<List<T>> read)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (read() is { Count: > 0 } found)
            {
                return found;
            }

            await Task.Delay(100);
        }

        return read();
    }
}
