using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG4 R7 to R9, R11 to R13, R15, R16: an advance of a business date on which no interest is due. Unless a test says
/// otherwise, the stand-in holds the plans of the default bank up to its business date, every job is off, and a job
/// that is started ends as a success at the first read.
/// </summary>
public sealed class AdvanceTests : AdvanceFixture
{
    private static readonly DateOnly Second = new(2026, 11, 2);
    private static readonly DateOnly Third = new(2026, 11, 3);

    [SetUp]
    public void JobsOff() => Bank.SwitchJobsOff();

    /// <summary>Holds the plans up to <paramref name="date"/>, and the business date <paramref name="date"/>.</summary>
    private void HoldsTo(DateOnly date)
    {
        Bank.Holds(PlansTo(date));
        Bank.BusinessDate = date;
    }

    private FakeBank.Job UsedJob => Bank.JobNamed("ACC_RBAL")!;

    [Test]
    public async Task An_advance_reads_starts_the_job_reads_it_once_and_moves_the_date_last()
    {
        HoldsTo(Second);

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo((string[])[.. AdvanceReads, StartJob, ReadJob, Move]));
        Assert.That(Bank.Writes.Single(sent => FakeBank.Below(sent).StartsWith("/jobs", StringComparison.Ordinal)).Body, Is.Null);
        Assert.That(JsonNode.DeepEquals(Body(Bank.Writes[^1]), DateBody(Third)), Is.True, Bank.Writes[^1].Body);
        Assert.That(Bank.Requests.Where(request => request.Contains("/savingsaccounts", StringComparison.Ordinal)), Is.Empty);
        Assert.That(OutputLines, Has.Length.EqualTo(2));
        Assert.That(OutputLines[0], Does.Contain("ACC_RBAL"));
        Assert.That(OutputLines[1], Does.Contain("2026-11-02").And.Contain("2026-11-03"));
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public async Task Afterwards_Fineract_has_the_next_business_date_and_the_advanced_one_as_its_close_of_business_date()
    {
        HoldsTo(Second);

        await Advance("2026-11-02");

        Assert.That(Bank.BusinessDate, Is.EqualTo(Third));
        var client = new FineractClient(Network, Time, new Uri("http://127.0.0.1:14480/fineract-provider/api/v1"), "default", "mifos", "x");
        var dates = ((Answer)await client.Send(HttpMethod.Get, "/businessdate")).Body;
        Assert.That(dates.EnumerateArray().Select(entry => (entry.GetProperty("type").GetString(), entry.GetProperty("date").GetRawText())), Is.EqualTo(new[]
        {
            ("BUSINESS_DATE", "[2026,11,3]"),
            ("COB_DATE", "[2026,11,2]"),
        }));
    }

    [Test]
    public async Task The_advance_waits_for_the_job_every_half_second_and_moves_after_its_run_ended()
    {
        HoldsTo(Second);
        Bank.RunningReads = 3;

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo((string[])[.. AdvanceReads, StartJob, ReadJob, ReadJob, ReadJob, ReadJob, Move]));
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.FromSeconds(1.5)));
    }

    [Test]
    public async Task A_run_that_was_there_before_is_not_taken_for_the_advances_own()
    {
        HoldsTo(Second);
        UsedJob.Version = 7;
        UsedJob.Status = "success";
        Bank.RunningReads = 1;

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests.Count(request => request == ReadJob), Is.EqualTo(2));
        Assert.That(UsedJob.Version, Is.EqualTo(8));
        Assert.That(Bank.Requests[^1], Is.EqualTo(Move));
    }

    [Test]
    public async Task A_job_that_fails_stops_the_advance_names_the_job_the_status_and_the_message_and_moves_nothing()
    {
        HoldsTo(Second);
        Bank.JobOutcome = _ => ("failed", "Made up for a test: the job failed.");

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("ACC_RBAL").And.Contain("failed").And.Contain("Made up for a test: the job failed."));
        Assert.That(Bank.Requests, Has.None.EqualTo(Move));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Second));
    }

    [Test]
    public async Task A_job_that_does_not_end_within_120_seconds_stops_the_advance_and_moves_nothing()
    {
        HoldsTo(Second);
        Bank.RunningReads = int.MaxValue;

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("ACC_RBAL").And.Contain("120"));
        Assert.That(Time.Elapsed, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(120)).And.LessThan(TimeSpan.FromSeconds(121)));
        Assert.That(Bank.Requests, Has.None.EqualTo(Move));
    }

    [Test]
    public async Task A_date_advanced_already_sends_only_reads_and_says_nothing_was_changed()
    {
        Bank.Holds(PlansTo(Second));
        Bank.BusinessDate = Third;

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Does.Contain("GET /businessdate"));
        Assert.That(WriteRequests, Is.Empty);
        Assert.That(OutputLines, Is.EqualTo(new[] { "Nothing was changed." }));
    }

    private async Task Refused(string date, params string[] named)
    {
        var exit = await Advance(date);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }

        Assert.That(WriteRequests, Is.Empty);
        Assert.That(Output.ToString(), Is.Empty);
    }

    [Test]
    public async Task A_Fineract_with_no_business_date_is_refused_and_open_comes_first()
    {
        Bank.BusinessDate = null;

        await Refused("2026-11-02", "no business date", "open");
    }

    [TestCase("2026-11-05")]
    [TestCase("2026-11-01")]
    public async Task A_business_date_that_is_not_the_one_advanced_is_refused_and_both_are_named(string held)
    {
        Bank.BusinessDate = DateOnly.Parse(held, System.Globalization.CultureInfo.InvariantCulture);

        await Refused("2026-11-02", held, "2026-11-02");
    }

    [Test]
    public async Task Jobs_that_are_on_are_refused_each_named_and_open_comes_first()
    {
        HoldsTo(Second);
        Bank.Jobs[0].Active = true;
        Bank.Jobs[5].Active = true;

        await Refused("2026-11-02", Bank.Jobs[0].ShortName, Bank.Jobs[5].ShortName, "open");
    }

    [Test]
    public async Task A_list_with_no_ACC_RBAL_is_refused()
    {
        HoldsTo(Second);
        Bank.Jobs.Remove(UsedJob);

        await Refused("2026-11-02", "ACC_RBAL");
    }

    [Test]
    public async Task An_ACC_RBAL_that_is_running_is_refused()
    {
        HoldsTo(Second);
        Bank.RunsAlready("ACC_RBAL");

        await Refused("2026-11-02", "ACC_RBAL", "running");
    }

    [TestCase("2026-11-30", "2026-12-01")]
    [TestCase("2026-12-31", "2027-01-01")]
    [TestCase("2027-02-28", "2027-03-01")]
    public async Task The_move_asks_for_the_day_after_the_business_date(string held, string next)
    {
        Bank.BusinessDate = DateOnly.Parse(held, System.Globalization.CultureInfo.InvariantCulture);

        var exit = await Advance(held);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests[^1], Is.EqualTo(Move));
        Assert.That(JsonNode.DeepEquals(Body(Bank.Writes[^1]), DateBody(DateOnly.Parse(next, System.Globalization.CultureInfo.InvariantCulture))), Is.True, Bank.Writes[^1].Body);
    }

    [Test]
    public async Task A_move_whose_answer_carries_another_date_fails()
    {
        HoldsTo(Second);
        Bank.Interfere = sent => FakeBank.Below(sent) == "/businessdate"
            ? new FakeBank.Interference(FakeBank.Json(200, """{"description":"Business Date","type":"BUSINESS_DATE","date":[2026,11,4]}"""), false)
            : null;

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("2026-11-03"));
    }

    [TestCase(new string[0], "needs a business date")]
    [TestCase(new[] { "2008-12-31" }, "2008-12-31 is before 2009-01-01")]
    [TestCase(new[] { "2026-11-01", "migration" }, "One argument too many: migration")]
    [TestCase(new[] { "2/11/2026" }, "is not a business date written yyyy-MM-dd")]
    [TestCase(new[] { "2026-11-02", "extra" }, "One argument too many: extra")]
    public async Task Wrong_arguments_exit_with_2_and_send_nothing(string[] arguments, string why)
    {
        var exit = await Advance(arguments);

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain(why));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_Fineract_cannot_be_reached_advance_exits_with_1_and_names_start()
    {
        Network.Respond = (_, _) => Task.FromResult(FakeFineract.NoResponse());

        Assert.That(await Advance("2026-11-02"), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("start"));
    }

    [Test]
    public async Task An_advance_does_not_read_the_plan()
    {
        var customer = Bank.AddCustomer(new FakeBank.Customer { ExternalId = "TEST-1", LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = First });
        var account = Bank.AddAccount(new FakeBank.Account
        {
            ExternalId = "TEST-ACCOUNT-1", ClientId = customer.Id, ProductId = Bank.Products["SNZD"], Status = 300,
            SubmittedOn = First, ApprovedOn = First, ActivatedOn = First,
        });
        Bank.AddTransaction(account, FakeBank.Deposit, 12.34m, First, "TEST-REF-1");
        Bank.BusinessDate = Second;

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo((string[])[.. AdvanceReads, StartJob, ReadJob, Move]));
    }
}
