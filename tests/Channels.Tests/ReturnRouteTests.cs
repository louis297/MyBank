using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Payments;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH6 R8 to R12: the return route in the frame, with a test database and the canned booking backend behind it. "The entry" is
/// the credit entry of an inward payment, which the payments module recorded and intake took in.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ReturnRouteTests : IDisposable
{
    private readonly CannedBookingBackend _backend = new();
    private TestDatabase _database = null!;
    private PaymentsOfTest _payments = null!;
    private ServedFeed _feed = null!;
    private BookingReference _credit = null!;
    private string _entry = string.Empty;

    [SetUp]
    public async Task ServeAnAccountWithAnInwardPayment()
    {
        _database = await TestRun.SharedDatabase();
        _payments = new PaymentsOfTest(_database.Payments);
        (_feed, _credit) = await Served();
        _entry = (await _feed.Stored()).Single().EntryId;
    }

    public void Dispose() => _payments?.Dispose();

    [Test]
    public async Task A_return_instruction_is_answered_and_the_backend_was_asked_for_one_debit_of_the_amount_that_came()
    {
        await using var program = await Program();

        using var answer = JsonDocument.Parse(await Result(program, Instruction()));

        Assert.That(answer.RootElement.EnumerateObject().Select(field => field.Name), Is.EqualTo(new[] { "paymentId", "answer" }));
        Assert.That(answer.RootElement.GetProperty("paymentId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        Assert.That(answer.RootElement.GetProperty("answer").GetString(), Is.EqualTo("accepted"));
        Assert.That(
            _backend.Asked.Select(asked => (asked.Account.Text, asked.Direction, asked.Amount.ToString(), asked.Amount.Currency.Code)),
            Is.EqualTo(new[] { (_feed.Account, Direction.Debit, "250.00", "NZD") }));
    }

    // ---- The form (R8) ----

    [TestCase("instructionId", "")]
    [TestCase("instructionId", "123456789012345678901234567890123456")]
    [TestCase("instructionId", "ret_1")]
    [TestCase("returnOf", "")]
    [TestCase("returnOf", "123456789012345678901234567890123456")]
    [TestCase("returnOf", "1678 3607")]
    public async Task A_value_outside_its_form_answers_400_before_anything_is_read(string field, string value)
    {
        // The stores are on a server that does not exist: a read would be a fault.
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        await using var program = await Program(nowhere, nowhere);
        var instruction = Instruction();
        instruction[field] = value;

        await AssertInvalid(program, instruction, field);
    }

    [TestCase("payee")]
    [TestCase("amount")]
    [TestCase("returnOf")]
    public async Task A_body_with_another_field_or_without_one_answers_400_and_nothing_is_recorded(string field)
    {
        await using var program = await Program();
        var instruction = Instruction();
        if (!instruction.Remove(field))
        {
            instruction[field] = new JsonObject { ["name"] = "Aroha" };
        }

        await AssertInvalid(program, instruction, field);
        Assert.That(await Recorded(), Is.Zero);
    }

    [Test]
    public async Task An_account_number_outside_its_form_answers_400_and_nothing_is_recorded()
    {
        await using var program = await Program();

        await AssertInvalid(program, Instruction(), "accountNumber", account: "9900010000002000");
        Assert.That(await Recorded(), Is.Zero);
    }

    // ---- The account (R9) ----

    [Test]
    public async Task The_four_cases_of_an_unknown_account_look_the_same_and_nothing_is_recorded()
    {
        var (givenToNobody, _) = await StartedFeed(_database.Channels);
        var ofAnother = (await ServedFeed.Empty(_database.Channels)).Account;
        await using var caller = await Program();
        await using var nobody = await Program(caller: "nobody");

        var bodies = new List<string>();
        foreach (var (program, account) in new[] { (nobody, _feed.Account), (caller, Account()), (caller, givenToNobody), (caller, ofAnother) })
        {
            using var response = await Send(program, Instruction(), account);
            var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownAccount");
            Assert.That(body.TryGetProperty("detail", out _), Is.False);
            bodies.Add(body.GetRawText().Replace(body.GetProperty("traceId").GetString()!, "", StringComparison.Ordinal));
        }

        Assert.That(bodies.Distinct().Count(), Is.EqualTo(1), string.Join("\n", bodies));
        Assert.That(await Recorded(), Is.Zero);
        Assert.That(_backend.Asked, Is.Empty);
    }

    // ---- Finding the entry (R10), and what is handed over (R11) ----

    [Test]
    public async Task The_booking_reference_of_the_entry_is_handed_over_with_what_the_client_sent()
    {
        var debit = await _payments.Booked(_feed.Account);
        _feed.Canned.Add(_feed.Canned.MovementOf("2", Direction.Debit, 600m, booking: debit));
        await _feed.Run();
        var ofAPayment = (await _feed.Stored())[1].EntryId;

        Assert.That(await HandedOver(_entry), Is.EqualTo((Sent(_entry), _credit)));
        Assert.That(await HandedOver(ofAPayment), Is.EqualTo((Sent(ofAPayment), debit)), "it does not look at what the entry is");
    }

    [Test]
    public async Task An_entry_that_is_not_there_and_one_with_no_booking_reference_give_none()
    {
        _feed.Canned.Credit("2", 10m);
        await _feed.Run();
        var ofNoPayment = (await _feed.Stored())[1].EntryId;
        var nobodys = new string('0', 32);

        Assert.That(await HandedOver(nobodys), Is.EqualTo((Sent(nobodys), (BookingReference?)null)));
        Assert.That(await HandedOver(_entry.ToUpperInvariant() + "A"), Is.EqualTo((Sent(_entry.ToUpperInvariant() + "A"), (BookingReference?)null)), "the entry id as it came");
        Assert.That(await HandedOver(ofNoPayment), Is.EqualTo((Sent(ofNoPayment), (BookingReference?)null)));
    }

    [Test]
    public async Task An_entry_of_the_callers_other_account_gives_none()
    {
        var (other, _) = await Served(_feed.Caller);
        var ofTheOther = (await other.Stored()).Single().EntryId;

        Assert.That(await HandedOver(ofTheOther), Is.EqualTo((Sent(ofTheOther), (BookingReference?)null)));
    }

    [Test]
    public async Task On_a_stopped_feed_an_entry_that_the_bank_gave_out_is_found_and_one_above_the_serving_limit_is_not()
    {
        _feed.Canned.Add(_feed.Canned.MovementOf("2", Direction.Credit, 250m, booking: await _payments.Inward(_feed.Account)));
        _feed.Canned.Balance = Primitives.Money.Of(1m, _feed.Canned.Currency);
        await _feed.Run();
        var feed = await FeedById(_database.Channels, _feed.FeedId);
        Assert.That((feed.StoppedSince is null, feed.ServingLimit), Is.EqualTo((false, 1L)));
        var above = (await _feed.Stored())[1].EntryId;

        Assert.That(await HandedOver(above), Is.EqualTo((Sent(above), (BookingReference?)null)));

        await using var program = await Program();
        Assert.That(await Result(program, Instruction()), Does.Contain("\"accepted\""));
    }

    // ---- The three outcomes (R11) ----

    [Test]
    public async Task An_inward_payment_that_has_gone_back_is_answered_200_rejected_with_the_code_of_the_reason()
    {
        await _payments.SentBack(_feed.Account, _credit);
        await using var program = await Program();

        using var answer = JsonDocument.Parse(await Result(program, Instruction()));

        Assert.That(answer.RootElement.EnumerateObject().Select(field => field.Name), Is.EqualTo(new[] { "paymentId", "answer", "rejectionReason" }));
        Assert.That((answer.RootElement.GetProperty("answer").GetString(), answer.RootElement.GetProperty("rejectionReason").GetString()), Is.EqualTo(("rejected", "FF12")));
        Assert.That(_backend.Asked, Is.Empty);
    }

    [Test]
    public async Task An_instruction_id_that_was_used_with_another_entry_answers_409()
    {
        await using var program = await Program();
        await Result(program, Instruction());

        using var response = await Send(program, Instruction(returnOf: new string('0', 32)));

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
    public async Task Another_method_answers_405_and_says_which_is_allowed()
    {
        await using var program = await Program();

        using var response = await program.Client.GetAsync(Path(_feed.Account));

        await Responses.IsError(response, HttpStatusCode.MethodNotAllowed, "unknownRoute");
        Assert.That(response.Content.Headers.Allow, Is.EqualTo(new[] { "POST" }));
    }

    /// <summary>A feed with one entry, that of the credit of an inward payment, and the credit's booking reference.</summary>
    private async Task<(ServedFeed Feed, BookingReference Credit)> Served(string? caller = null)
    {
        var feed = await ServedFeed.Empty(_database.Channels, caller: caller);
        feed.Bookings = _payments.Known;
        var credit = await _payments.Inward(feed.Account);
        feed.Canned.Add(feed.Canned.MovementOf("1", Direction.Credit, 250m, booking: credit));
        await feed.Run();
        return (feed, credit);
    }

    /// <summary>What the route hands to the payments module for a return instruction that names an entry.</summary>
    private async Task<(ReturnInstruction, BookingReference?)> HandedOver(string returnOf)
    {
        var watched = new WatchedReturns();
        await using var program = await Program(returns: watched);
        await Result(program, Instruction(returnOf));
        return watched.Taken.Single();
    }

    private ReturnInstruction Sent(string returnOf) => new(_feed.Caller, "ret-1", AccountNumber.Of(_feed.Account), returnOf);

    private Task<FrameProgram> Program(string? channels = null, string? payments = null, string? caller = null, IReturnTaking? returns = null)
    {
        var configuration = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Channels"] = channels ?? _database.Channels,
            ["ConnectionStrings:Payments"] = payments ?? _database.Payments,
        };
        return FrameProgram.Start(
            _ => RouteTable.Routes,
            new CredentialsOfTest((caller ?? _feed.Caller, FrameProgram.Secret)),
            configuration,
            builder =>
            {
                builder.Services.AddSingleton(TimeProvider.System);
                builder.Services.AddChannelsStore(builder.Configuration);
                builder.Services.AddPayments(builder.Configuration, _ => _backend);
                builder.Services.AddPaymentsTaking();
                if (returns is not null)
                {
                    builder.Services.AddSingleton(returns);
                }
            });
    }

    private JsonObject Instruction(string? returnOf = null) => new() { ["instructionId"] = "ret-1", ["returnOf"] = returnOf ?? _entry };

    private static string Path(string account) => $"/v1/accounts/{account}/return-instructions";

    private async Task<HttpResponseMessage> Send(FrameProgram program, JsonObject instruction, string? account = null)
    {
        using var content = new StringContent(instruction.ToJsonString(), Encoding.UTF8, "application/json");
        var response = await program.Client.PostAsync(Path(account ?? _feed.Account), content);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(text, Does.Not.Contain("MB-"), "a booking reference in a response");
        await using var context = PaymentsStore.Contexts(_database.Payments).Create();
        var inwardPaymentId = await context.Bookings.Where(row => row.BookingReference == _credit.Text).Select(row => row.InwardPaymentId).SingleAsync();
        Assert.That(text, Does.Not.Contain(inwardPaymentId!), "an inward payment id in a response");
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

    /// <summary>How many instructions the payments module holds for the caller, and for nobody.</summary>
    private async Task<int> Recorded()
    {
        await using var context = PaymentsStore.Contexts(_database.Payments).Create();
        return await context.Instructions.CountAsync(row => row.CorporateCustomerId == _feed.Caller || row.CorporateCustomerId == "nobody");
    }

    /// <summary>A payments module that keeps what it is handed, and accepts it.</summary>
    private sealed class WatchedReturns : IReturnTaking
    {
        public List<(ReturnInstruction Instruction, BookingReference? ReturnOfBooking)> Taken { get; } = [];

        public Task<TakingOutcome> Take(ReturnInstruction instruction, BookingReference? returnOfBooking, CancellationToken cancellationToken)
        {
            Taken.Add((instruction, returnOfBooking));
            return Task.FromResult<TakingOutcome>(new TakingOutcome.Answered(new string('a', 32), new PaymentAnswer.Accepted()));
        }
    }
}
