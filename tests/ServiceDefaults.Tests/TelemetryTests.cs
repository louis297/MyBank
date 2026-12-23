using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MyBank.ServiceDefaults.Tests.Support;
using MyBank.TestSupport.Otlp;

namespace MyBank.ServiceDefaults.Tests;

/// <summary>
/// SK3 R9: telemetry over OTLP. Not run in parallel with other tests: the instrumentation of ASP.NET Core
/// listens to every program in the process.
/// </summary>
[NonParallelizable]
public sealed class TelemetryTests
{
    private const string Name = "test-host";

    [Test]
    public async Task Given_an_endpoint_it_sends_logs_metrics_and_traces_under_its_name()
    {
        using var receiver = OtlpReceiver.Start();
        await using (var program = await SmallProgram.Start(Name, Configuration(receiver)))
        {
            using var response = await program.Client.GetAsync("/nothing");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            await program.Stop();
        }

        Assert.That(receiver.Logs, Is.Not.Empty);
        Assert.That(receiver.Metrics, Is.Not.Empty);
        Assert.That(receiver.Spans, Is.Not.Empty);
        Assert.That(receiver.Items.Select(item => item.ServiceName).Distinct(), Is.EqualTo(new[] { Name }));
        Assert.That(receiver.Spans.Where(span => Path(span) == "/nothing"), Has.Exactly(1).Items);
        Assert.That(receiver.Metrics.Select(metric => metric.Name), Has.Some.EqualTo("http.server.request.duration"));
        Assert.That(receiver.Metrics.Select(metric => metric.Name), Has.Some.StartWith("dotnet."));
    }

    [Test]
    public async Task It_sends_the_metrics_of_every_meter_of_the_bank_and_of_no_other()
    {
        using var receiver = OtlpReceiver.Start();
        await using (var program = await SmallProgram.Start(Name, Configuration(receiver)))
        {
            var meters = program.Services.GetRequiredService<IMeterFactory>();
            meters.Create("MyBank.Test").CreateCounter<long>("mybank.test.things").Add(1);
            meters.Create("Other.Test").CreateCounter<long>("other.test.things").Add(1);
            await program.Stop();
        }

        Assert.That(receiver.Metrics.Select(metric => metric.Name), Has.Some.EqualTo("mybank.test.things"));
        Assert.That(receiver.Metrics.Select(metric => metric.Name), Has.None.EqualTo("other.test.things"));
    }

    [Test]
    public async Task It_sends_no_span_for_a_health_check()
    {
        using var receiver = OtlpReceiver.Start();
        await using (var program = await SmallProgram.Start(Name, Configuration(receiver)))
        {
            (await program.Client.GetAsync("/alive")).Dispose();
            (await program.Client.GetAsync("/health")).Dispose();
            (await program.Client.GetAsync("/nothing")).Dispose();
            await program.Stop();
        }

        Assert.That(receiver.Spans.Select(Path), Has.Some.EqualTo("/nothing"));
        Assert.That(receiver.Spans.Select(Path), Has.None.EqualTo("/alive").And.None.EqualTo("/health"));
    }

    /// <summary>The last two digits of a traceparent say whether the caller records the trace: 01 when it does, 00 when not.</summary>
    [TestCase("01")]
    [TestCase("00")]
    public async Task It_sends_a_span_for_a_request_whatever_the_caller_says_of_recording_the_trace(string flags)
    {
        const string TraceId = "0af7651916cd43dd8448eb211c80319c";
        using var receiver = OtlpReceiver.Start();
        await using (var program = await SmallProgram.Start(Name, Configuration(receiver)))
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/nothing");
            request.Headers.Add("traceparent", $"00-{TraceId}-b7ad6b7169203331-{flags}");
            (await program.Client.SendAsync(request)).Dispose();
            await program.Stop();
        }

        Assert.That(receiver.Spans.Where(span => Path(span) == "/nothing").Select(span => span.TraceId), Is.EqualTo(new[] { TraceId }));
    }

    [Test]
    public async Task Given_no_endpoint_it_starts_and_answers()
    {
        await using var program = await SmallProgram.Start(Name, new Dictionary<string, string?>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = string.Empty,
        });

        using var response = await program.Client.GetAsync("/alive");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private static Dictionary<string, string?> Configuration(OtlpReceiver receiver) => new()
    {
        ["OTEL_EXPORTER_OTLP_ENDPOINT"] = receiver.Endpoint.ToString(),
        ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf",
    };

    private static string? Path(OtlpReceiver.Item span) =>
        span.Attributes.TryGetValue("url.path", out var path) ? path : null;
}
