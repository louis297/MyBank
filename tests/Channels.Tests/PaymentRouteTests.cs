using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Instructions;
using MyBank.Channels.Tests.Support;
using MyBank.Payments;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH4 R11 to R13: the payment route in the frame, with a test database and the canned booking backend behind it.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class PaymentRouteTests
{
    private readonly CannedBookingBackend _backend = new();
    private TestDatabase _database = null!;
    private string _caller = string.Empty;
    private string _account = string.Empty;

    [SetUp]
    public async Task ServeAnAccount()
    {
        _database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.Empty(_database.Channels);
        (_caller, _account) = (feed.Caller, feed.Account);
    }

    [Test]
    public async Task An_instruction_is_answered_and_the_backend_was_asked_for_one_debit()
    {
        await using var program = await Program();

        using var answer = JsonDocument.Parse(await Result(program, Instruction()));

        Assert.That(answer.RootElement.EnumerateObject().Select(field => field.Name), Is.EqualTo(new[] { "paymentId", "answer" }));
        Assert.That(answer.RootElement.GetProperty("paymentId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        Assert.That(answer.RootElement.GetProperty("answer").GetString(), Is.EqualTo("accepted"));
        Assert.That(
            _backend.Asked.Select(asked => (asked.Account.Text, asked.Direction, asked.Amount.ToString(), asked.Amount.Currency.Code)),
            Is.EqualTo(new[] { (_account, Direction.Debit, "600.00", "NZD") }));
    }

    private static IEnumerable<TestCaseData> OtherForms()
    {
        yield return Case("instructionId", "", "empty");
        yield return Case("instructionId", new string('a', 36), "of 36 characters");
        yield return Case("instructionId", "pay_1", "with an underscore");
        yield return Case("instructionId", "päy", "with a letter that is not ASCII");
        yield return Case("amount.currency", "XXX", "XXX");
        yield return Case("amount.currency", "nzd", "in small letters");
        yield return Case("amount.amount", "0", "zero");
        yield return Case("amount.amount", "0.00", "0.00");
        yield return Case("amount.amount", "-1.00", "below zero");
        yield return Case("amount.amount", "10.505", "finer than the currency");
        yield return Case("amount.amount", "1e2", "with an exponent");
        yield return Case("amount.amount", "", "empty");
        yield return Case("payee.name", new string('a', 141), "of 141 characters");
        yield return Case("payee.name", "Harbour\nSupplies", "with a line feed");
        yield return Case("payee.name", "Harbour\u2028Supplies", "with a line separator");
        yield return Case("payee.name", "Harbour\uFFFF", "with U+FFFF");
        yield return Case("payee.name", "", "empty");
        yield return Case("payee.account", new string('1', 35), "of 35 characters");
        yield return Case("payee.account", "", "empty");
        yield return Case("reference", new string('a', 141), "of 141 characters");
        yield return Case("reference", "", "empty");

        static TestCaseData Case(string field, string value, string name) => new TestCaseData(field, value).SetName($"Answers 400: {field} {name}");
    }

    [TestCaseSource(nameof(OtherForms))]
    public async Task A_value_outside_its_form_answers_400_before_anything_is_read(string field, string value)
    {
        // The stores are on a server that does not exist: a read would be a fault.
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        await using var program = await Program(nowhere, nowhere);

        await AssertInvalid(program, With(field, value), field);
    }

    [Test]
    public async Task An_account_number_outside_its_form_answers_400()
    {
        await using var program = await Program();

        await AssertInvalid(program, Instruction(), "accountNumber", account: "9900010000002000");
        Assert.That(await Recorded(), Is.Empty);
    }

    [TestCase("Te Whānau Trading Company")]
    [TestCase(" two  spaces ")]
    [TestCase(" ")]
    public async Task A_text_is_kept_as_it_came(string name)
    {
        await using var program = await Program();

        await Result(program, With("payee.name", name));

        Assert.That((await Recorded()).Select(row => row.PayeeName), Is.EqualTo(new[] { name }));
    }

    [Test]
    public async Task A_text_is_measured_in_code_points()
    {
        var longest = string.Concat(Enumerable.Repeat("\U0001F6A2", 140));
        await using var program = await Program();

        await Result(program, With("payee.name", longest));

        Assert.That((await Recorded()).Select(row => row.PayeeName), Is.EqualTo(new[] { longest }));
        await AssertInvalid(program, With("payee.name", longest + "a"), "payee.name");
    }

    [Test]
    public async Task The_four_cases_of_an_unknown_account_look_the_same_and_come_before_the_currency()
    {
        var (givenToNobody, _) = await StartedFeed(_database.Channels);
        var ofAnother = (await ServedFeed.Empty(_database.Channels)).Account;
        await using var caller = await Program();
        await using var nobody = await Program(caller: "nobody");

        var bodies = new List<string>();
        foreach (var (program, account, currency) in new[]
        {
            (nobody, _account, "NZD"), (caller, Account(), "NZD"), (caller, givenToNobody, "NZD"), (caller, ofAnother, "NZD"), (caller, ofAnother, "USD"),
        })
        {
            using var response = await Send(program, With("amount.currency", currency), account);
            var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownAccount");
            Assert.That(body.TryGetProperty("detail", out _), Is.False);
            bodies.Add(body.GetRawText().Replace(body.GetProperty("traceId").GetString()!, "", StringComparison.Ordinal));
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
        Assert.That(await Recorded(), Is.Empty);
        Assert.That(_backend.Asked, Is.Empty);
    }

    [Test]
    public async Task An_amount_in_another_currency_than_the_accounts_answers_400_and_nothing_is_recorded()
    {
        await using var program = await Program();

        await AssertInvalid(program, With("amount.currency", "USD"), "amount.currency");

        Assert.That(await Recorded(), Is.Empty);
    }

    [Test]
    public async Task An_amount_in_yen_to_an_account_in_yen_is_taken()
    {
        var yen = await ServedFeed.Empty(_database.Channels, "JPY", _caller);
        await using var program = await Program();
        var instruction = With("amount.currency", "JPY");
        instruction["amount"]!["amount"] = "1050";

        using var response = await Send(program, instruction, yen.Account);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_backend.Asked.Select(asked => asked.Amount.ToString()), Is.EqualTo(new[] { "1050" }));
    }

    [Test]
    public async Task A_stopped_feed_takes_an_instruction()
    {
        var feed = await ServedFeed.Empty(_database.Channels, caller: _caller);
        feed.Canned.Credit("1", 1000m);
        feed.Canned.Balance = Primitives.Money.Of(1m, feed.Canned.Currency);
        await feed.Run();
        Assert.That((await FeedById(_database.Channels, feed.FeedId)).StoppedSince, Is.Not.Null);
        await using var program = await Program();

        using var response = await Send(program, Instruction(), feed.Account);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("\"accepted\""));
    }

    [Test]
    public async Task A_refusal_is_answered_200_rejected_with_the_code_of_the_reason()
    {
        _backend.Answer = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);
        await using var program = await Program();

        using var answer = JsonDocument.Parse(await Result(program, Instruction()));

        Assert.That(answer.RootElement.EnumerateObject().Select(field => field.Name), Is.EqualTo(new[] { "paymentId", "answer", "rejectionReason" }));
        Assert.That((answer.RootElement.GetProperty("answer").GetString(), answer.RootElement.GetProperty("rejectionReason").GetString()), Is.EqualTo(("rejected", "AM04")));
    }

    [Test]
    public async Task An_instruction_id_that_was_used_with_another_amount_answers_409()
    {
        await using var program = await Program();
        await Result(program, Instruction());

        using var response = await Send(program, With("amount.amount", "600.01"));

        var body = await Responses.IsError(response, HttpStatusCode.Conflict, "instructionIdReused");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
    }

    [Test]
    public async Task An_instruction_that_has_no_answer_yet_answers_503()
    {
        _backend.Answer = new BookingAnswer.TryAgainLater("the canned backend is out of reach");
        await using var program = await Program();

        using var response = await Send(program, Instruction());

        var body = await Responses.IsError(response, HttpStatusCode.ServiceUnavailable, "unavailable");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
    }

    [Test]
    public async Task With_no_backend_an_instruction_answers_503_and_nothing_is_recorded()
    {
        await using var program = await Program(hasBackend: false);

        using var response = await Send(program, Instruction());

        await Responses.IsError(response, HttpStatusCode.ServiceUnavailable, "unavailable");
        Assert.That(await Recorded(), Is.Empty);
    }

    private Task<FrameProgram> Program(string? channels = null, string? payments = null, string? caller = null, bool hasBackend = true)
    {
        var configuration = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Channels"] = channels ?? _database.Channels,
            ["ConnectionStrings:Payments"] = payments ?? _database.Payments,
        };
        return FrameProgram.Start(
            _ => [PaymentRoute.SendPaymentInstruction],
            new CredentialsOfTest((caller ?? _caller, FrameProgram.Secret)),
            configuration,
            builder =>
            {
                builder.Services.AddSingleton(TimeProvider.System);
                builder.Services.AddChannelsStore(builder.Configuration);
                builder.Services.AddPayments(builder.Configuration, hasBackend ? _ => _backend : null);
                builder.Services.AddPaymentsTaking();
            });
    }

    private static JsonObject Instruction() => new()
    {
        ["instructionId"] = "pay-1",
        ["amount"] = new JsonObject { ["amount"] = "600.00", ["currency"] = "NZD" },
        ["payee"] = new JsonObject { ["name"] = "Harbour Supplies Ltd", ["account"] = "06-0501-0987654-001" },
        ["reference"] = "Order 88",
    };

    /// <summary>The instruction with another value in one field, which a path such as payee.account names.</summary>
    private static JsonObject With(string field, string value)
    {
        var instruction = Instruction();
        var path = field.Split('.');
        (path.Length == 1 ? instruction : (JsonObject)instruction[path[0]]!)[path[^1]] = value;
        return instruction;
    }

    private async Task<HttpResponseMessage> Send(FrameProgram program, JsonObject instruction, string? account = null)
    {
        using var content = new StringContent(instruction.ToJsonString(), Encoding.UTF8, "application/json");
        var response = await program.Client.PostAsync($"/v1/accounts/{account ?? _account}/payment-instructions", content);
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("MB-"), "a booking reference in a response");
        return response;
    }

    /// <summary>The body of an instruction that is answered with a result.</summary>
    private async Task<string> Result(FrameProgram program, JsonObject instruction)
    {
        using var response = await Send(program, instruction);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        Responses.HasContractHeaders(response);
        return text;
    }

    private async Task AssertInvalid(FrameProgram program, JsonObject instruction, string named, string? account = null)
    {
        using var response = await Send(program, instruction, account);
        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
    }

    /// <summary>What the payments module holds for the caller.</summary>
    private async Task<IReadOnlyList<PaymentInstructionRecord>> Recorded()
    {
        await using var context = PaymentsStore.Contexts(_database.Payments).Create();
        return await context.Instructions.AsNoTracking().Where(row => row.CorporateCustomerId == _caller || row.CorporateCustomerId == "nobody").ToListAsync();
    }
}
