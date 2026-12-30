using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG4 R17 to R19, R22: <c>rebuild</c> removes the bank, starts Fineract, loads the reference data, opens it, and then
/// books and advances each business date of the stretch. The stand-in for Docker succeeds at everything, and the
/// stand-in for Fineract is a new Fineract after <c>remove</c>.
/// </summary>
public sealed class RebuildTests : AdvanceFixture
{
    private const string Remove = "down --volumes";
    private const string HealthUri = LegacyBankFixture.HealthUri;

    private static readonly DateOnly December = new(2026, 12, 1);
    private static readonly DateOnly Last = new(2026, 12, 5);

    /// <summary>What the health route gives. By default UP.</summary>
    private Func<HttpResponseMessage> Health { get; set; } = () => CannedHandler.CannedResponse(200, "health-up");

    /// <summary>A failure to give back for a call, by its Compose arguments.</summary>
    private Dictionary<string, DockerResult> Failures { get; } = [];

    /// <summary>How many requests the handler had been sent when Docker was asked to remove, each time.</summary>
    private List<int> SentAtRemove { get; } = [];

    [SetUp]
    public void NewFineractAfterRemove()
    {
        Bank.Empty();
        var bank = Network.Respond;
        Network.Respond = (sent, token) =>
        {
            if (sent.Uri.ToString() == HealthUri)
            {
                return Task.FromResult(Health());
            }

            if (sent.Method == "POST" && FakeBank.Below(sent) == "/authentication")
            {
                var password = JsonNode.Parse(sent.Body!)!["password"]!.GetValue<string>();
                return Task.FromResult(password == Store.Find(PasswordName.Api)
                    ? CannedHandler.CannedResponse(200, "authentication-accepted")
                    : CannedHandler.CannedResponse(401, "authentication-refused"));
            }

            return bank(sent, token);
        };
        Secrets.Add(LegacyBankFixture.CannedKey);
        Docker.Respond = call =>
        {
            if (Failures.TryGetValue(call.Compose, out var failure))
            {
                return failure;
            }

            if (call.Arguments[^1].StartsWith("UPDATE", StringComparison.Ordinal))
            {
                return Bank.Psql(call.Arguments[^1]);
            }

            if (call.Compose == Remove)
            {
                SentAtRemove.Add(Network.Sent.Count);
                Bank.Empty();
            }

            return DockerResult.Success();
        };
    }

    private Task<int> Rebuild(TimeSpan? step = null) => Rebuild([], step);

    private async Task<int> Rebuild(string[] words, TimeSpan? step = null)
    {
        var run = Run(["rebuild", .. words]);
        await Time.RunUntil(run, step ?? TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(900));
        return await run;
    }

    /// <summary>The requests sent to Fineract's API that are not a GET, as method and path, health route left out.</summary>
    private IEnumerable<string> ApiWrites(int from = 0) =>
        Network.Sent.Skip(from).Where(sent => sent.Method != "GET").Select(sent => $"{sent.Method} {FakeBank.Below(sent)}");

    private static IEnumerable<string> OnJobsOfTheImage =>
        new FakeBank(new CannedHandler()).Jobs.Where(job => job.Active).Select(job => $"PUT /jobs/short-name/{job.ShortName}");

    /// <summary>
    /// The accounts that the advance of a first day of a month posts: active then, and activated before it. On the first
    /// business date these are the accounts of a bank with dirty data that are long unused (MG6 R12).
    /// </summary>
    private IEnumerable<string> PostedOn(DateOnly first) =>
        Bank.Accounts.Values
            .Where(account => account.ActivatedOn < first && (account.ClosedOn is null || account.ClosedOn > first))
            .OrderBy(account => account.Id)
            .Select(account => AdvanceInterestTests.PostInterest(account.Id));

    /// <summary>
    /// MG4 R13: what the advance of the last business date asks besides: the interest of every account that is active then,
    /// in the order of their ids. Nothing is opened, closed or activated after it.
    /// </summary>
    private IEnumerable<string> CalculatedAtTheEnd() =>
        Bank.Accounts.Values
            .Where(account => account.Status == 300)
            .OrderBy(account => account.Id)
            .Select(account => AdvanceCalculateInterestTests.CalculateInterest(account.Id));

    /// <summary>The writes of a whole rebuild on a new Fineract, in order.</summary>
    private IEnumerable<string> RebuildWrites() => RebuildWrites(PlansTo(Last));

    private IEnumerable<string> RebuildWrites(IReadOnlyList<Plan> plans)
    {
        return
        [
            "POST /authentication",
            .. LoadFixture.AllWrites,
            .. OnJobsOfTheImage,
            Move,
            .. plans.SelectMany(plan => (IEnumerable<string>)
            [
                .. WritesOf(plan.Steps),
                .. plan.Date.Day == 1 ? PostedOn(plan.Date) : [],
                .. plan == plans[^1] ? CalculatedAtTheEnd() : [],
                StartJob,
                Move,
            ]),
        ];
    }

    [Test]
    public async Task A_rebuild_removes_starts_loads_opens_and_books_and_advances_each_business_date_in_order()
    {
        var exit = await Rebuild();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Docker.ComposeCalls.First(), Is.EqualTo(Remove));
        Assert.That(SentAtRemove, Is.EqualTo(new[] { 0 }));
        Assert.That(ApiWrites(), Is.EqualTo(RebuildWrites()));
        var moves = Bank.DateWrites.Where(write => write.Held is not null).ToList();
        Assert.That(moves, Has.Count.EqualTo(35));
        Assert.That(moves[^1].Asked, Is.EqualTo(new DateOnly(2026, 12, 6)));

        var requests = Bank.Requests;
        int MovesBefore(int index) => requests.Take(index).Count(request => request == Move);
        var lists = requests.Select((request, index) => (request, index)).Where(sent => sent.request.StartsWith("GET /savingsaccounts?", StringComparison.Ordinal));
        Assert.That(lists.Select(sent => MovesBefore(sent.index)).Distinct(), Is.EqualTo(new[] { 1, 31, 35 }));
        var interest = requests.Select((request, index) => (request, index)).Where(sent => sent.request.EndsWith("?command=postInterest", StringComparison.Ordinal)).ToList();
        Assert.That(interest, Is.Not.Empty);
        Assert.That(interest.Select(sent => MovesBefore(sent.index)).Distinct(), Is.EqualTo(new[] { 31 }));

        Assert.That(OutputLines[^1], Does.Contain("2026-11-01").And.Contain("2026-12-05").And.Contain("2026-12-06"));
        Assert.That(OutputLines[^1], Does.Contain("seed=1 first=2026-11-01 customers=100 dirty=no"));
        Assert.That(Docker.Calls.Select(call => call.Arguments[^1]), Has.None.StartsWith("UPDATE"));
    }

    // ---- MG4 R13: the interest of every account, once, in the last advance ----

    [TestCase(false)]
    [TestCase(true)]
    public async Task Only_the_advance_of_the_last_business_date_asks_for_the_interest_of_each_active_account(bool migration)
    {
        var exit = await Rebuild(migration ? MigrationToTheThird : ["last=2026-11-03"]);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        var requests = Bank.Requests.ToList();
        var asked = requests.Select((request, index) => (request, index)).Where(sent => sent.request.EndsWith("?command=calculateInterest", StringComparison.Ordinal)).ToList();
        Assert.That(asked.Select(sent => sent.request), Is.EqualTo(CalculatedAtTheEnd()).And.Not.Empty);
        Assert.That(asked.Select(sent => requests.Take(sent.index).Count(request => request == Move)).Distinct(), Is.EqualTo(new[] { 3 }), "the third date is open");
        Assert.That(requests.FindLastIndex(request => request == StartJob), Is.GreaterThan(asked[^1].index));
        Assert.That(Bank.Accounts.Values.Any(account => account.WrittenBalance is not null), Is.EqualTo(migration), "corrupt comes after the last advance");
    }

    [Test]
    public async Task After_a_rebuild_the_control_report_has_one_date_in_its_lines_of_interest()
    {
        Assert.That(await Rebuild(["last=2026-11-03"]), Is.EqualTo(Command.Done), Error.ToString());
        Output.GetStringBuilder().Clear();

        Assert.That(await Run("report"), Is.EqualTo(Command.Done), Error.ToString());

        var dates = OutputLines.Where(line => line.StartsWith("interest-as-at ", StringComparison.Ordinal)).Select(line => line.Split(' ')[2]).ToList();
        Assert.That(dates.Where(date => date != "none").Distinct(), Is.EqualTo(new[] { "2026-11-03" }));
        Assert.That(dates.Count(date => date == "2026-11-03"), Is.EqualTo(2), "one line for each currency");
    }

    // ---- MG6 R32: the bank it is told ----

    private static readonly DateOnly Third = new(2026, 11, 3);

    private static readonly string[] MigrationToTheThird = ["migration", "last=2026-11-03"];

    [Test]
    public async Task Rebuild_migration_builds_that_bank_over_its_stretch_calls_corrupt_last_and_names_the_bank_and_every_kind()
    {
        var exit = await Rebuild(MigrationToTheThird);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Docker.ComposeCalls.First(), Is.EqualTo(Remove));
        Assert.That(ApiWrites(), Is.EqualTo(RebuildWrites(PlansTo(BankInput.Migration, Third))));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Third.AddDays(1)));
        var states = ImpossibleState.Of(BankInput.Migration, Third);
        Assert.That(states, Is.Not.Empty);
        var statements = Docker.Calls.Select(call => call.Arguments[^1]).ToList();
        Assert.That(statements.TakeLast(states.Count), Has.All.StartsWith("UPDATE"));
        Assert.That(statements.Count(statement => statement.StartsWith("UPDATE", StringComparison.Ordinal)), Is.EqualTo(states.Count));
        Assert.That(Bank.Accounts.Values.Count(account => account.WrittenBalance is not null), Is.EqualTo(states.Count), "no advance came after it");

        var kinds = Enum.GetValues<DirtyKind>();
        var last = OutputLines.TakeLast(kinds.Length + 1).ToList();
        Assert.That(last[0], Does.Contain("seed=1 first=2026-11-01 customers=300 dirty=yes").And.Contain("2026-11-01").And.Contain("2026-11-03").And.Contain("2026-11-04"));
        var records = DirtyDataList.Of(BankInput.Migration, Third).Records;
        Assert.That(last.Skip(1), Is.EqualTo(kinds.Select(kind => $"{DirtyRecord.Word(kind)} {records.Count(record => record.Kind == kind)}")));
    }

    [Test]
    public async Task When_corrupt_fails_rebuild_stops_there_and_names_it()
    {
        var bank = Docker.Respond;
        Docker.Respond = call => call.Arguments[^1].StartsWith("UPDATE", StringComparison.Ordinal) ? FakeDocker.Gives("UPDATE 0\n") : bank(call);

        Assert.That(await Rebuild(MigrationToTheThird), Is.EqualTo(Command.Failed));

        Assert.That(Error.ToString(), Does.Contain("rebuild stopped at corrupt").And.Contain("UPDATE 0"));
        Assert.That(Output.ToString(), Does.Not.Contain("Rebuilt"));
    }

    [Test]
    public async Task Afterwards_Fineract_holds_every_step_of_the_35_plans_once_no_job_that_is_on_and_nothing_on_the_sixth_of_December()
    {
        Assert.That(await Rebuild(), Is.EqualTo(Command.Done), Error.ToString());

        foreach (var plan in PlansTo(Last))
        {
            foreach (var step in plan.Steps)
            {
                switch (step.Kind)
                {
                    case StepKind.OpenCustomer:
                        Assert.That(Bank.Customers[step.Customer!.Number].ActivationDate, Is.EqualTo(plan.Date));
                        break;
                    case StepKind.OpenAccount:
                        Assert.That(Bank.Accounts[step.Account!.Number.ToString()].ActivatedOn, Is.EqualTo(plan.Date));
                        break;
                    case StepKind.TaxNumber:
                        Assert.That(Bank.Customers[step.Customer!.Number].Identifiers.Select(identifier => identifier.Key), Is.EqualTo(new[] { step.TaxNumber }));
                        break;
                    case StepKind.Close:
                        var closed = Bank.Accounts[step.Account!.Number.ToString()];
                        Assert.That((closed.Status, closed.ClosedOn), Is.EqualTo((600, (DateOnly?)plan.Date)));
                        break;
                    default:
                        var held = Bank.Accounts.Values.SelectMany(account => account.Transactions).Where(transaction => transaction.ExternalId == step.Reference).ToList();
                        Assert.That(held, Has.Count.EqualTo(1), step.Reference);
                        Assert.That(held[0].Date, Is.EqualTo(plan.Date));
                        break;
                }
            }
        }

        var sixth = new DateOnly(2026, 12, 6);
        Assert.That(JobsOn, Is.Empty);
        Assert.That(Bank.BusinessDate, Is.EqualTo(sixth));
        Assert.That(Bank.Accounts.Values.SelectMany(account => account.Transactions).Where(transaction => transaction.Date == sixth), Is.Empty);
        Assert.That(Bank.Customers.Values.Where(customer => customer.ActivationDate == sixth), Is.Empty);
        Assert.That(Bank.InterestPostings.Select(posting => posting.Date).Distinct(), Is.EqualTo(new[] { December }));
    }

    private async Task Stops(params string[] named)
    {
        Assert.That(await Rebuild(), Is.EqualTo(Command.Failed));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }
    }

    [Test]
    public async Task When_Compose_fails_to_remove_rebuild_stops_there()
    {
        Failures[Remove] = FakeDocker.Fails("Made up for a test: compose down failed.");

        await Stops("remove");

        Assert.That(Docker.ComposeCalls, Is.EqualTo(new[] { Remove }));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_Fineract_does_not_become_ready_rebuild_stops_at_start()
    {
        Health = () => CannedHandler.CannedResponse(200, "health-down");

        Assert.That(await Rebuild(TimeSpan.FromSeconds(2)), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("start"));
        Assert.That(Network.Sent.Where(sent => sent.Uri.ToString() != HealthUri), Is.Empty);
    }

    [Test]
    public async Task When_a_piece_of_the_reference_data_is_refused_rebuild_stops_at_the_load()
    {
        Bank.Interfere = sent => FakeBank.Below(sent) == "/glaccounts" ? FakeBank.Interference.Refused(403, "error.msg.glaccount.duplicate") : null;

        await Stops("load", "error.msg.glaccount.duplicate");

        Assert.That(ApiWrites().Where(write => write.Contains("/jobs", StringComparison.Ordinal) || write == Move), Is.Empty);
    }

    [Test]
    public async Task When_a_deposit_of_the_third_of_November_is_refused_rebuild_stops_at_its_booking_and_names_the_date()
    {
        var third = new DateOnly(2026, 11, 3);
        var refuse = true;
        Bank.Interfere = sent => refuse && Bank.BusinessDate == third && sent.Uri.Query.Contains("command=deposit", StringComparison.Ordinal)
            ? FakeBank.Interference.Refused(403, "validation.msg.domain.rule.violation", "error.msg.made.up")
            : null;

        await Stops("book", "2026-11-03");

        Assert.That(Bank.Requests[^1], Does.EndWith("?command=deposit"));
        Assert.That(Bank.DateWrites, Has.Count.EqualTo(3));
        Assert.That(Bank.BusinessDate, Is.EqualTo(third));
    }

    [Test]
    public async Task When_the_job_of_the_fourth_of_November_fails_rebuild_stops_at_its_advance_and_books_nothing_of_the_fifth()
    {
        var fourth = new DateOnly(2026, 11, 4);
        Bank.JobOutcome = date => date == fourth ? ("failed", "Made up for a test.") : ("success", null);

        await Stops("advance", "2026-11-04");

        Assert.That(Bank.BusinessDate, Is.EqualTo(fourth));
        Assert.That(Bank.Accounts.Values.SelectMany(account => account.Transactions).Where(transaction => transaction.Date > fourth), Is.Empty);
        Assert.That(Bank.Requests[^1], Is.EqualTo(ReadJob));
    }

    [Test]
    public async Task A_rebuild_after_one_that_stopped_removes_first_and_books_the_first_business_date_from_its_first_step()
    {
        var third = new DateOnly(2026, 11, 3);
        var refuse = true;
        Bank.Interfere = sent => refuse && Bank.BusinessDate == third && sent.Uri.Query.Contains("command=deposit", StringComparison.Ordinal)
            ? FakeBank.Interference.Refused(403, "validation.msg.domain.rule.violation", "error.msg.made.up")
            : null;
        await Rebuild();
        refuse = false;
        var calls = Docker.ComposeCalls.Count();
        var sent = Network.Sent.Count;

        var exit = await Rebuild();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Docker.ComposeCalls.ElementAt(calls), Is.EqualTo(Remove));
        Assert.That(SentAtRemove[^1], Is.EqualTo(sent));
        Assert.That(ApiWrites(sent), Is.EqualTo(RebuildWrites()));
    }

    [Test]
    public async Task Rebuild_with_an_argument_exits_with_2_and_asks_nothing_of_Docker()
    {
        var exit = await Run("rebuild", "extra");

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain("extra"));
        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(Network.Sent, Is.Empty);
    }
}
