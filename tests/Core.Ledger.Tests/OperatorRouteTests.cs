using System.Net;
using System.Text.Json;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL1 R25 and R26: the four operator routes of the ledger, in the operator frame. Ana is the operator.</summary>
public sealed class OperatorRouteTests : LedgerFixture
{
    private const string FirstBusinessDates = "/operator/core/first-business-date";
    private const string Current = "/operator/core/business-date";
    private const string Closed = "/operator/core/closed-business-dates";

    private static readonly BusinessDate Second = First.AddDays(1);
    private OperatorRouteProgram _program = null!;

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
        }
    }

    [Test]
    public async Task The_first_business_date_is_set_once()
    {
        await Empty();
        await Start();

        await Answers(_program.Post(FirstBusinessDates, """{ "firstBusinessDate": "2027-03-01", "calendarMode": "fastForward" }"""), """{"outcome":"set","firstBusinessDate":"2027-03-01","calendarMode":"fastForward"}""");
        await Answers(_program.Post(FirstBusinessDates, """{ "firstBusinessDate": "2027-03-01", "calendarMode": "fastForward" }"""), """{"outcome":"alreadySet","firstBusinessDate":"2027-03-01","calendarMode":"fastForward"}""");
        const string Otherwise = """{"outcome":"setOtherwise","firstBusinessDate":"2027-03-01","calendarMode":"fastForward"}""";
        await Answers(_program.Post(FirstBusinessDates, """{ "firstBusinessDate": "2027-03-02", "calendarMode": "fastForward" }"""), Otherwise);
        await Answers(_program.Post(FirstBusinessDates, """{ "firstBusinessDate": "2027-03-01", "calendarMode": "realCalendar" }"""), Otherwise);
        await Answers(_program.Post(FirstBusinessDates, """{ "firstBusinessDate": "2027-03-01" }"""), Otherwise);

        Assert.That((await Record())!.SetBy, Is.EqualTo("ana"));
    }

    [Test]
    public async Task With_no_mode_it_is_set_on_the_real_calendar_which_has_not_reached_every_date()
    {
        await Empty();
        await Start();

        await Answers(_program.Post(FirstBusinessDates, """{ "firstBusinessDate": "9999-12-31" }"""), """{"outcome":"laterThanCalendar","calendarDate":"2027-03-01"}""");
        await Answers(_program.Post(FirstBusinessDates, """{ "firstBusinessDate": "2027-03-01" }"""), """{"outcome":"set","firstBusinessDate":"2027-03-01","calendarMode":"realCalendar"}""");
    }

    [TestCase("""{ "firstBusinessDate": "2026-11-1" }""", "firstBusinessDate")]
    [TestCase("""{ "firstBusinessDate": "2026-02-30" }""", "firstBusinessDate")]
    [TestCase("""{ "firstBusinessDate": "2026-11-01", "calendarMode": "fast" }""", "calendarMode")]
    [TestCase("""{ "firstBusinessDate": "2026-11-01", "calendarMode": "FastForward" }""", "calendarMode")]
    [TestCase("""{ "firstBusinessDate": "2026-11-01", "date": "2026-11-01" }""", "date")]
    [TestCase("""{ "calendarMode": "fastForward" }""", "firstBusinessDate")]
    public async Task A_first_business_date_outside_its_form_answers_400_and_sets_nothing(string body, string named)
    {
        await Empty();
        await Start();

        AssertInvalid(await _program.Post(FirstBusinessDates, body), named);

        Assert.That(await Record(), Is.Null);
    }

    [Test]
    public async Task The_business_date_of_a_core_that_was_never_started_is_none()
    {
        await Empty();
        await Start();

        await Answers(_program.Get(Current), """{"state":"none","takingBusiness":false}""");
        await Answers(_program.Post(Closed, """{ "businessDate": "2027-03-01" }"""), """{"outcome":"noBusinessDate"}""");
        await Answers(_program.Get($"{Closed}/2027-03-01"), """{"outcome":"unknownBusinessDate"}""");
    }

    [Test]
    public async Task The_business_date_in_fast_forward_says_nothing_of_the_calendar()
    {
        await InFastForward();
        await Start();
        await Answers(_program.Get(Current), """{"state":"open","businessDate":"2027-03-01","calendarMode":"fastForward","firstBusinessDate":"2027-03-01","setBy":"test-fixture","setDateTime":"2027-03-01T02:00:00Z","openedDateTime":"2027-03-01T02:00:00Z","takingBusiness":true}""");

        Clock.Advance(TimeSpan.FromMinutes(1));
        await Closing().Start(First, CancellationToken.None);
        await Answers(_program.Get(Current), """{"state":"closing","businessDate":"2027-03-01","calendarMode":"fastForward","firstBusinessDate":"2027-03-01","setBy":"test-fixture","setDateTime":"2027-03-01T02:00:00Z","openedDateTime":"2027-03-01T02:00:00Z","closingSinceDateTime":"2027-03-01T02:01:00Z","takingBusiness":false,"notTakingBusinessReason":"closing"}""");
    }

    [Test]
    public async Task The_business_date_on_the_real_calendar_says_when_it_is_due_and_how_far_it_is_behind()
    {
        await OnTheRealCalendar();
        await Start();
        await Answers(_program.Get(Current), """{"state":"open","businessDate":"2027-03-01","calendarMode":"realCalendar","firstBusinessDate":"2027-03-01","setBy":"test-fixture","setDateTime":"2027-03-01T02:00:00Z","openedDateTime":"2027-03-01T02:00:00Z","takingBusiness":true,"due":false,"dueDateTime":"2027-03-01T11:00:00Z","daysBehind":0}""");

        Clock.SetUtcNow(new DateTimeOffset(2027, 3, 3, 12, 0, 0, TimeSpan.Zero));
        await Answers(_program.Get(Current), """{"state":"open","businessDate":"2027-03-01","calendarMode":"realCalendar","firstBusinessDate":"2027-03-01","setBy":"test-fixture","setDateTime":"2027-03-01T02:00:00Z","openedDateTime":"2027-03-01T02:00:00Z","takingBusiness":false,"notTakingBusinessReason":"due","due":true,"dueDateTime":"2027-03-01T11:00:00Z","daysBehind":3}""");
    }

    [Test]
    public async Task A_close_is_asked_for_and_read_until_it_is_done()
    {
        await InFastForward();
        await Start();
        await Answers(_program.Get($"{Closed}/2027-03-01"), """{"outcome":"found","businessDate":"2027-03-01","state":"open","openedDateTime":"2027-03-01T02:00:00Z"}""");

        await Answers(_program.Post(Closed, """{ "businessDate": "2027-03-01" }"""), """{"outcome":"recorded"}""");
        await Answers(_program.Post(Closed, """{ "businessDate": "2027-03-01" }"""), """{"outcome":"alreadyRequested"}""");
        await Answers(_program.Get($"{Closed}/2027-03-01"), """{"outcome":"found","businessDate":"2027-03-01","state":"open","openedDateTime":"2027-03-01T02:00:00Z","closeRequest":{"state":"requested","requestedBy":"ana","requestedDateTime":"2027-03-01T02:00:00Z"}}""");
        Assert.That((await Requests()).Single().RequestedBy, Is.EqualTo("ana"));

        Clock.Advance(TimeSpan.FromMinutes(1));
        await Close(First);
        await RequestsForEod().EndThoseOfClosedDates(Second, CancellationToken.None);
        await Answers(_program.Get($"{Closed}/2027-03-01"), """{"outcome":"found","businessDate":"2027-03-01","state":"closed","openedDateTime":"2027-03-01T02:00:00Z","closingSinceDateTime":"2027-03-01T02:01:00Z","closedDateTime":"2027-03-01T02:01:00Z","closeRequest":{"state":"done","requestedBy":"ana","requestedDateTime":"2027-03-01T02:00:00Z","endedDateTime":"2027-03-01T02:01:00Z"}}""");
        await Answers(_program.Post(Closed, """{ "businessDate": "2027-03-01" }"""), """{"outcome":"alreadyClosed"}""");
        await Answers(_program.Post(Closed, """{ "businessDate": "2028-03-03" }"""), """{"outcome":"tooFarAhead","businessDate":"2027-03-02","latestBusinessDate":"2028-03-02"}""");
        await Answers(_program.Post(Closed, """{ "businessDate": "2028-03-02" }"""), """{"outcome":"recorded"}""");
        await Answers(_program.Get($"{Closed}/2027-03-09"), """{"outcome":"unknownBusinessDate"}""");
        Assert.That((await Picture()).Current!.Date, Is.EqualTo(Second));
    }

    [Test]
    public async Task On_the_real_calendar_the_read_says_why_a_request_was_refused()
    {
        await OnTheRealCalendar();
        await Start();
        await _program.Post(Closed, """{ "businessDate": "2027-03-01" }""");
        await Answers(_program.Post(Closed, """{ "businessDate": "2027-03-02" }"""), """{"outcome":"notTheBusinessDate","businessDate":"2027-03-01"}""");
        await RequestsForEod().Refuse(First, CancellationToken.None);

        await Answers(_program.Get($"{Closed}/2027-03-01"), """{"outcome":"found","businessDate":"2027-03-01","state":"open","openedDateTime":"2027-03-01T02:00:00Z","closeRequest":{"state":"refused","reason":"notDue","requestedBy":"ana","requestedDateTime":"2027-03-01T02:00:00Z","endedDateTime":"2027-03-01T02:00:00Z"}}""");
    }

    [Test]
    public async Task A_business_date_outside_its_form_answers_400()
    {
        await InFastForward();
        await Start();

        AssertInvalid(await _program.Post(Closed, """{ "businessDate": "2027-3-1" }"""), "businessDate");
        AssertInvalid(await _program.Post(Closed, "{}"), "businessDate");
        AssertInvalid(await _program.Get($"{Closed}/2026-11-1"), "businessDate");

        Assert.That(await Requests(), Is.Empty);
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await InFastForward();
        await Start();
        _program.Client.DefaultRequestHeaders.Authorization = new("Bearer", "another0123456789abcdefghijklmnopqrs");

        foreach (var answer in new[]
        {
            await _program.Post(FirstBusinessDates, """{ "firstBusinessDate": "2027-03-01" }"""),
            await _program.Get(Current),
            await _program.Post(Closed, """{ "businessDate": "2027-03-01" }"""),
            await _program.Get($"{Closed}/2027-03-01"),
        })
        {
            Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.Unauthorized), answer.Body);
        }

        Assert.That(await Requests(), Is.Empty);
    }

    private async Task Start() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);

    private static async Task Answers(Task<(HttpStatusCode Status, string Body)> request, string body) =>
        Assert.That(await request, Is.EqualTo((HttpStatusCode.OK, body)));

    private static void AssertInvalid((HttpStatusCode Status, string Body) answer, string named)
    {
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.BadRequest), answer.Body);
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
    }
}
