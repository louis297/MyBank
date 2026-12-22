using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH5 R24 and R25: the four operator routes of Payments, in the operator frame, each test on a fresh database.</summary>
public sealed class OperatorRouteTests : GoingBackFixture
{
    private const string InwardPayments = "/operator/payments/inward-payments";
    private const string Returns = "/operator/payments/returned-outward-payments";
    private const string Windows = "/operator/payments/settlement-windows";

    private const string Injection =
        """
        {
          "requestId": "2026-12-23-inward-1",
          "accountNumber": "99-0001-0000002-000",
          "amount": { "amount": "250.00", "currency": "NZD" },
          "payer": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
          "reference": "INV 20417"
        }
        """;

    private OperatorRouteProgram _program = null!;

    protected override bool OnAFreshDatabase => true;

    [SetUp]
    public async Task StartTheProgram() => _program = await OperatorRouteProgram.Start(Store, Time);

    [TearDown]
    public async Task StopTheProgram() => await _program.DisposeAsync();

    [Test]
    public async Task An_inward_payment_is_recorded_under_the_name_of_the_credential_and_a_repeat_gets_the_same()
    {
        var first = await _program.Post(InwardPayments, Injection);
        var again = await _program.Post(InwardPayments, Injection);

        Assert.That(first.Status, Is.EqualTo(HttpStatusCode.OK), first.Body);
        var kept = (await InwardInStore(AccountNumber.Of("99-0001-0000002-000"))).Single();
        Assert.That(first.Body, Is.EqualTo($$"""{"outcome":"recorded","inwardPaymentId":"{{kept.Record.InwardPaymentId}}"}"""));
        Assert.That(again, Is.EqualTo(first));
        Assert.That((kept.Record.InjectedBy, kept.Record.Content()), Is.EqualTo((Operator, Inward(AccountNumber.Of("99-0001-0000002-000")))));
        Assert.That(first.Body, Does.Not.Contain("MB-"));
    }

    [Test]
    public async Task A_request_id_with_other_content_answers_409_with_no_detail()
    {
        await _program.Post(InwardPayments, Injection);

        var (status, body) = await _program.Post(InwardPayments, Injection.Replace("250.00", "251.00", StringComparison.Ordinal));

        Assert.That(status, Is.EqualTo(HttpStatusCode.Conflict), body);
        Assert.That((Text(body, "kind"), Text(body, "detail")), Is.EqualTo(("requestIdReused", (string?)null)));
    }

    [TestCase("""{ "amount": "250.00", "currency": "NZD" }""", "\"250.00\"", "amount")]
    [TestCase("\"account\": \"12-3456-0123456-000\"", "\"account\": \"12-3456-0123456-000\", \"note\": \"x\"", "payer.note")]
    [TestCase("\"requestId\": \"2026-12-23-inward-1\",", "", "requestId")]
    [TestCase("2026-12-23-inward-1", "2026/12/23", "requestId")]
    [TestCase("99-0001-0000002-000", "9900010000002000", "accountNumber")]
    public async Task An_injection_outside_its_form_answers_400_and_names_what_was_wrong(string sound, string wrong, string named)
    {
        AssertInvalid(await _program.Post(InwardPayments, Injection.Replace(sound, wrong, StringComparison.Ordinal)), named);

        await using var context = Contexts.Create();
        Assert.That(await context.InwardPayments.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task A_window_is_asked_for_and_read_until_it_is_settled()
    {
        var first = await _program.Post(Windows, """{ "requestId": "2026-12-23-window-1" }""");
        var again = await _program.Post(Windows, """{ "requestId": "2026-12-23-window-1" }""");
        Assert.That(first.Status, Is.EqualTo(HttpStatusCode.OK), first.Body);
        Assert.That(first.Body, Is.EqualTo("""{"outcome":"recorded","windowNumber":1}"""));
        Assert.That(again, Is.EqualTo(first));

        Assert.That(await _program.Get($"{Windows}/1"), Is.EqualTo((HttpStatusCode.OK,
            """{"outcome":"found","windowNumber":1,"state":"requested","requestedBy":"ana","requestedDateTime":"2026-12-22T09:30:00Z","paymentsSent":0,"bookings":0,"bookingsNotBooked":0}""")));

        await _program.Post(InwardPayments, Injection);
        await Take(Instruction());
        Time.Advance(TimeSpan.FromMilliseconds(6900));
        await StartClearing();
        Assert.That(await _program.Get($"{Windows}/1"), Is.EqualTo((HttpStatusCode.OK,
            """{"outcome":"found","windowNumber":1,"state":"settled","requestedBy":"ana","requestedDateTime":"2026-12-22T09:30:00Z","cutOffDateTime":"2026-12-22T09:30:06Z","settledDateTime":"2026-12-22T09:30:06Z","paymentsSent":1,"bookings":1,"bookingsNotBooked":0}""")));
    }

    [Test]
    public async Task A_window_that_is_not_there_is_unknown() =>
        Assert.That(await _program.Get($"{Windows}/2147483647"), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownWindow"}""")));

    [TestCase("three")]
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("%2B1")]
    [TestCase("2147483648")]
    public async Task A_value_that_is_no_window_number_answers_400(string value) =>
        AssertInvalid(await _program.Get($"{Windows}/{value}"), "windowNumber");

    [Test]
    public async Task A_request_for_a_window_with_no_request_id_in_its_form_answers_400() =>
        AssertInvalid(await _program.Post(Windows, """{ "requestId": "window 1" }"""), "requestId");

    [Test]
    public async Task A_payment_comes_back_once_and_only_when_it_was_sent()
    {
        await Take(Instruction());
        var paymentId = (await TheOne()).Record.PaymentId;

        Assert.That(await SayReturned("r-1", "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37"), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownPayment"}""")));
        Assert.That(await SayReturned("r-1", paymentId), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"notSent","state":"accepted"}""")));

        await AskForWindow();
        await StartClearing();
        Assert.That(await SayReturned("r-1", paymentId), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"recorded"}""")));
        Assert.That(await SayReturned("r-1", paymentId), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"recorded"}""")));
        Assert.That(await SayReturned("r-2", paymentId), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"alreadyReturned"}""")));
        Assert.That((await SayReturned("r-1", paymentId, "AC06")).Status, Is.EqualTo(HttpStatusCode.Conflict));

        await using var context = Contexts.Create();
        Assert.That((await context.Returns.SingleAsync()).RequestedBy, Is.EqualTo(Operator));
    }

    [Test]
    public async Task What_a_return_instruction_sent_does_not_come_back()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        await SendBack(instruction, inward);

        Assert.That(await SayReturned("r-1", await PaymentIdOf(instruction)), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"notAnOutwardPayment"}""")));
    }

    [TestCase("r 1", "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "AC04", "requestId")]
    [TestCase("r-1", "9d2f/6c1e", "AC04", "paymentId")]
    [TestCase("r-1", "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "XX99", "returnReason")]
    public async Task A_return_outside_its_form_answers_400(string requestId, string paymentId, string reason, string named) =>
        AssertInvalid(await SayReturned(requestId, paymentId, reason), named);

    [Test]
    public async Task With_no_good_credential_each_route_answers_401_and_writes_nothing()
    {
        _program.Client.DefaultRequestHeaders.Authorization = null;

        Assert.That((await _program.Post(InwardPayments, Injection)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await _program.Post(Windows, """{ "requestId": "w-1" }""")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await SayReturned("r-1", "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await _program.Get($"{Windows}/1")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));

        await using var context = Contexts.Create();
        Assert.That((await context.InwardPayments.CountAsync(), await context.Windows.CountAsync()), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Another_method_answers_405_and_says_which_is_allowed()
    {
        using var response = await _program.Client.GetAsync(InwardPayments);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        Assert.That(response.Content.Headers.Allow, Is.EqualTo(new[] { "POST" }));
        Assert.That(Text(await response.Content.ReadAsStringAsync(), "kind"), Is.EqualTo("unknownRoute"));
    }

    private Task<(HttpStatusCode Status, string Body)> SayReturned(string requestId, string paymentId, string reason = "AC04") =>
        _program.Post(Returns, $$"""{ "requestId": "{{requestId}}", "paymentId": "{{paymentId}}", "returnReason": "{{reason}}" }""");

    private static void AssertInvalid((HttpStatusCode Status, string Body) answer, string named)
    {
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.BadRequest), answer.Body);
        Assert.That(Text(answer.Body, "kind"), Is.EqualTo("invalidRequest"));
        Assert.That(Text(answer.Body, "detail"), Does.Contain($"'{named}'"));
    }

    private static string? Text(string body, string member)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty(member, out var value) ? value.GetString() : null;
    }
}
