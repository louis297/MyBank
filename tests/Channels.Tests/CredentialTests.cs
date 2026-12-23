using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Channels.Credentials;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Platform;
using MyBank.Testing;
using MyBank.TestSupport.Otlp;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH7 R10 to R14: the credential check, at the frame and against the channel store, with a corporate customer and a live
/// credential of the test's own.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class CredentialTests
{
    private string _store = string.Empty;
    private string _customer = string.Empty;
    private Secret _secret = null!;

    [SetUp]
    public async Task IssueACredential()
    {
        _store = (await TestRun.SharedDatabase()).Channels;
        _customer = await MadeCustomer(_store);
        _secret = await Issue();
    }

    [TestCase("Bearer")]
    [TestCase("bearer")]
    [TestCase("BEARER")]
    public async Task With_a_good_credential_the_route_is_given_its_corporate_customer(string scheme)
    {
        await using var program = await Program();

        Assert.That(await CallerOf(program, $"{scheme} {_secret.Text}"), Is.EqualTo(_customer));
    }

    [Test]
    public async Task Every_request_with_no_good_credential_gets_the_same_401_and_calls_no_route()
    {
        await using var program = await Program();
        var withdrawn = await Issue();
        await Withdraw(withdrawn);
        var good = _secret.Text;

        var bodies = new List<string>();
        foreach (var authorization in new[]
        {
            null,
            "Bearer",
            "Bearer ",
            $"Basic {good}",
            $"Bearer  {good}",
            $"Bearer {good} x",
            $"Bearer {WithLastCharacterChanged(good)}",
            $"Bearer {(good[0] == '0' ? '1' : '0')}{good[1..]}",
            $"Bearer {NeverIssued().Text}",
            $"Bearer {withdrawn.Text}",
        })
        {
            using var response = await Send(program, authorization);
            bodies.Add(await Unauthenticated(response));
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
        Assert.That(program.RoutesCalled, Is.Zero);
        AssertNothingHolds(program, good, withdrawn.Text);
    }

    [Test]
    public async Task Two_authorization_headers_the_first_of_them_good_answer_401()
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.Send(
            new Uri(program.Client.BaseAddress!, "/"), "GET", "/v1/things", $"Authorization: Bearer {_secret.Text}", $"Authorization: Bearer {NeverIssued().Text}");

        Assert.That(status, Is.EqualTo(401), text);
        Assert.That(text, Does.Contain("WWW-Authenticate: Bearer"));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task A_space_at_the_end_of_the_header_is_no_part_of_its_value()
    {
        // RFC 9110, section 5.5: white space around a field value is not part of it. The server drops it before the
        // frame sees the header, so the secret presented is the one that was issued.
        await using var program = await Program();

        var (status, text) = await RawRequest.Send(new Uri(program.Client.BaseAddress!, "/"), "GET", "/v1/things", $"Authorization: Bearer {_secret.Text} ");

        Assert.That(status, Is.EqualTo(200), text);
    }

    [Test]
    public async Task A_text_of_another_form_is_answered_with_no_read_and_one_of_the_form_with_one()
    {
        var reads = new Reads();
        await using var program = await Program(reads);

        foreach (var authorization in new[] { null, $"Bearer {_secret.Text[..^1]}", $"Basic {_secret.Text}" })
        {
            using var refused = await Send(program, authorization);
            Assert.That((refused.StatusCode, reads.Count), Is.EqualTo((HttpStatusCode.Unauthorized, 0)), authorization);
        }

        using var unknown = await Send(program, $"Bearer {NeverIssued().Text}");
        Assert.That((unknown.StatusCode, reads.Count), Is.EqualTo((HttpStatusCode.Unauthorized, 1)));
        using var good = await Send(program, $"Bearer {_secret.Text}");
        Assert.That((good.StatusCode, reads.Count), Is.EqualTo((HttpStatusCode.OK, 2)));
    }

    [TestCase("GET", "/v1/nothing")]
    [TestCase("PUT", "/v1/things")]
    [TestCase("GET", "/v2/things")]
    [TestCase("GET", "/v1/faults")]
    public async Task With_no_good_credential_a_request_learns_nothing_else(string method, string path)
    {
        await using var program = await Program();

        using var response = await Send(program, $"Bearer {NeverIssued().Text}", method, path);

        await Unauthenticated(response);
        Assert.That(response.Content.Headers.Allow, Is.Empty);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task With_no_good_credential_no_byte_of_a_large_body_is_read()
    {
        await using var program = await Program();
        var body = new byte[10 * 1024 * 1024];
        Array.Fill(body, (byte)'x');
        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        using var response = await program.Anonymous.PostAsync("/v1/things", content);

        await Unauthenticated(response);
        Assert.That(program.BodyBytesRead, Is.Zero);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task A_credential_is_refused_from_its_withdrawal_on_and_a_new_one_is_good_at_once_in_every_bank_api()
    {
        await using var one = await Program();
        await using var other = await Program();
        foreach (var program in new[] { one, other })
        {
            Assert.That(await CallerOf(program, $"Bearer {_secret.Text}"), Is.EqualTo(_customer));
        }

        await Withdraw(_secret);
        foreach (var program in new[] { one, other })
        {
            using var response = await Send(program, $"Bearer {_secret.Text}");
            await Unauthenticated(response);
        }

        var next = await Issue();
        foreach (var program in new[] { one, other })
        {
            Assert.That(await CallerOf(program, $"Bearer {next.Text}"), Is.EqualTo(_customer));
        }
    }

    [Test]
    public async Task Two_live_credentials_of_one_corporate_customer_are_both_good()
    {
        await using var program = await Program();
        var second = await Issue();

        Assert.That(
            new[] { await CallerOf(program, $"Bearer {_secret.Text}"), await CallerOf(program, $"Bearer {second.Text}") },
            Is.EqualTo(new[] { _customer, _customer }));
    }

    [Test]
    public async Task A_check_that_cannot_be_made_is_a_fault_and_calls_no_credential_bad()
    {
        await using var program = await Program(new Reads { Fail = true });

        using var response = await Send(program, $"Bearer {_secret.Text}");

        var body = await Responses.IsError(response, HttpStatusCode.InternalServerError, "internalError");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
        Assert.That(response.Headers.WwwAuthenticate, Is.Empty);
        Assert.That(program.RoutesCalled, Is.Zero);
        Assert.That(
            program.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error && entry.Category.StartsWith("MyBank.", StringComparison.Ordinal)).ToList(),
            Has.Count.EqualTo(1));
        AssertNothingHolds(program, _secret.Text);
    }

    [Test]
    public async Task A_wrong_secret_of_a_credential_that_is_there_logs_one_warning_that_names_it()
    {
        await using var program = await Program();

        using var response = await Send(program, $"Bearer {WithLastCharacterChanged(_secret.Text)}");

        await Unauthenticated(response);
        Assert.That(Checks(program).Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Warning }));
        Assert.That(Checks(program)[0].Message, Does.Contain(_secret.Id.Text).And.Contain(_customer).And.Contain("wrong"));
        AssertNothingHolds(program, _secret.Text);
    }

    [Test]
    public async Task A_withdrawn_credential_logs_one_warning_that_says_so()
    {
        await using var program = await Program();
        await Withdraw(_secret);

        using var response = await Send(program, $"Bearer {_secret.Text}");

        await Unauthenticated(response);
        Assert.That(Checks(program).Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Warning }));
        Assert.That(Checks(program)[0].Message, Does.Contain(_secret.Id.Text).And.Contain(_customer).And.Contain("withdrawn"));
        AssertNothingHolds(program, _secret.Text);
    }

    [Test]
    public async Task A_good_credential_a_text_of_another_form_and_a_secret_never_issued_log_nothing()
    {
        await using var program = await Program();

        foreach (var (authorization, status) in new (string?, HttpStatusCode)[]
        {
            ($"Bearer {_secret.Text}", HttpStatusCode.OK),
            (null, HttpStatusCode.Unauthorized),
            ("Bearer of-another-form", HttpStatusCode.Unauthorized),
            ($"Bearer {NeverIssued().Text}", HttpStatusCode.Unauthorized),
        })
        {
            using var response = await Send(program, authorization);
            Assert.That(response.StatusCode, Is.EqualTo(status), authorization);
        }

        Assert.That(Checks(program), Is.Empty);
        AssertNothingHolds(program, _secret.Text);
    }

    [Test]
    [NonParallelizable]
    public async Task The_span_of_a_request_names_the_corporate_customer_and_the_credential_and_no_secret()
    {
        using var receiver = OtlpReceiver.Start();
        await using (var program = await Program(configuration: new Dictionary<string, string?>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = receiver.Endpoint.ToString(),
            ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf",
        }))
        {
            using var good = await Send(program, $"Bearer {_secret.Text}", path: "/v1/things/tagged");
            using var refused = await Send(program, $"Bearer {WithLastCharacterChanged(_secret.Text)}", path: "/v1/things/untagged");
            await program.Stop();
        }

        var tagged = Span("/v1/things/tagged");
        Assert.That(
            (tagged.GetValueOrDefault("mybank.corporate_customer.id"), tagged.GetValueOrDefault("mybank.credential.id")),
            Is.EqualTo((_customer, _secret.Id.Text)));
        Assert.That(Span("/v1/things/untagged").Keys, Has.None.StartsWith("mybank."));
        Assert.That(receiver.Spans.SelectMany(span => span.Attributes.Values), Has.None.Contains(_secret.Text[(CredentialId.Length + 1)..]));

        IReadOnlyDictionary<string, string> Span(string path) =>
            receiver.Spans.Single(span => span.Attributes.TryGetValue("url.path", out var asked) && asked == path).Attributes;
    }

    /// <summary>The made-up routes behind the frame, with the credential check of the bank over the channel store.</summary>
    private Task<FrameProgram> Program(Reads? reads = null, Dictionary<string, string?>? configuration = null) => FrameProgram.Start(
        FrameProgram.Routes,
        credentials: null,
        new Dictionary<string, string?>(configuration ?? []) { ["ConnectionStrings:Channels"] = _store },
        builder =>
        {
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddChannelsStore(builder.Configuration);
            builder.Services.AddChannelsCredentials();
            if (reads is not null)
            {
                builder.Services.AddSingleton(new ModuleContexts<ChannelsDbContext>(
                    _store,
                    options => new ChannelsDbContext(new DbContextOptionsBuilder<ChannelsDbContext>(options).AddInterceptors(reads).Options)));
            }
        });

    private async Task<Secret> Issue() =>
        ((IssueOutcome.Issued)await new CredentialIssuing(Contexts(_store), TimeProvider.System, NullLogger<CredentialIssuing>.Instance)
            .Issue(_customer, Guid.NewGuid().ToString("N"), "local", CancellationToken.None)).Secret;

    private async Task Withdraw(Secret secret) => Assert.That(
        await new CredentialWithdrawing(Contexts(_store), TimeProvider.System, NullLogger<CredentialWithdrawing>.Instance).Withdraw(secret.Id.Text, "local", CancellationToken.None),
        Is.EqualTo(WithdrawOutcome.Withdrawn));

    private static Secret NeverIssued() =>
        Secret.Make(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16), System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    private static string WithLastCharacterChanged(string secret) => secret[..^1] + (secret[^1] == 'A' ? 'E' : 'A');

    private static async Task<HttpResponseMessage> Send(FrameProgram program, string? authorization, string method = "GET", string path = "/v1/things")
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (authorization is not null)
        {
            Assert.That(request.Headers.TryAddWithoutValidation("Authorization", authorization), Is.True);
        }

        return await program.Anonymous.SendAsync(request);
    }

    /// <summary>The corporate customer id that a route was given, for a request that is good.</summary>
    private static async Task<string?> CallerOf(FrameProgram program, string authorization)
    {
        using var response = await Send(program, authorization, path: "/v1/asked");
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        using var body = JsonDocument.Parse(text);
        return body.RootElement.GetProperty("caller").GetString();
    }

    /// <summary>Checks that a response is the one answer to a request with no good credential, and gives back its body without the trace id.</summary>
    private static async Task<string> Unauthenticated(HttpResponseMessage response)
    {
        var body = await Responses.IsError(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
        Assert.That(response.Headers.WwwAuthenticate.Select(header => header.ToString()), Is.EqualTo(new[] { "Bearer" }));
        return body.GetRawText().Replace(body.GetProperty("traceId").GetString()!, "", StringComparison.Ordinal);
    }

    /// <summary>What the check logged.</summary>
    private static IReadOnlyList<CapturedLogs.Entry> Checks(FrameProgram program) =>
        [.. program.Logs.Entries.Where(entry => entry.Category == typeof(CredentialCheck).FullName)];

    /// <summary>No log entry holds the part of a secret after its credential id. A secret with its last character changed counts.</summary>
    private static void AssertNothingHolds(FrameProgram program, params string[] secrets)
    {
        foreach (var secret in secrets)
        {
            Assert.That(program.Logs.Entries.Select(entry => $"{entry.Message} {entry.Exception}"), Has.None.Contains(secret[(CredentialId.Length + 1)..^1]));
        }
    }

    /// <summary>Counts the statements that read, and fails each when the test says so.</summary>
    private sealed class Reads : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public bool Fail { get; init; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return Fail ? throw new InvalidOperationException("The made-up store is out of reach.") : ValueTask.FromResult(result);
        }
    }
}
