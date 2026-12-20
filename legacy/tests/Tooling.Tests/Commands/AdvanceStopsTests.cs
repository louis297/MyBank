namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG4 R14: a refusal or a failure stops the advance, which names what it was doing and does not try again. The date
/// moves only after every account was answered, and the same advance again is the way on.
/// </summary>
public sealed class AdvanceStopsTests : AdvanceFixture
{
    private static readonly DateOnly December = new(2026, 12, 1);
    private static readonly DateOnly Second = new(2026, 11, 2);

    private const string Conflict = "error.msg.platform.service.query.conflict";

    [SetUp]
    public void JobsOff() => Bank.SwitchJobsOff();

    private void HoldsTo(DateOnly date)
    {
        Bank.Holds(PlansTo(date));
        Bank.BusinessDate = date;
    }

    private IReadOnlyList<FakeBank.Account> Posted =>
        [.. Bank.Accounts.Values.Where(account => account.Status == 300 && account.ActivatedOn < December).OrderBy(account => account.Id)];

    private static Func<SentRequest, FakeBank.Interference?> Once(Func<SentRequest, bool> which, FakeBank.Interference interference)
    {
        var done = false;
        return sent =>
        {
            if (done || !which(sent))
            {
                return null;
            }

            done = true;
            return interference;
        };
    }

    private static bool IsInterestOf(SentRequest sent, FakeBank.Account account) =>
        FakeBank.Below(sent) == $"/savingsaccounts/{account.Id}?command=postInterest";

    private static bool IsMove(SentRequest sent) => FakeBank.Below(sent) == "/businessdate";

    private IEnumerable<string> WritesSince(int sent) =>
        Bank.Requests.Skip(sent).Where(request => !request.StartsWith("GET ", StringComparison.Ordinal));

    [Test]
    public async Task A_refused_postInterest_stops_the_advance_names_the_account_and_the_code_and_leaves_the_date()
    {
        HoldsTo(December);
        var tenth = Posted[9];
        Bank.Interfere = Once(sent => IsInterestOf(sent, tenth), FakeBank.Interference.Refused(409, Conflict));

        var exit = await Advance("2026-12-01");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(tenth.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)).And.Contain(Conflict));
        Assert.That(Bank.Requests[^1], Is.EqualTo(AdvanceInterestTests.PostInterest(tenth.Id)));
        Assert.That(Bank.BusinessDate, Is.EqualTo(December));
    }

    [Test]
    public async Task A_second_advance_after_a_refusal_posts_every_account_again_then_runs_the_job_and_moves()
    {
        HoldsTo(December);
        var posted = Posted;
        Bank.Interfere = Once(sent => IsInterestOf(sent, posted[9]), FakeBank.Interference.Refused(409, Conflict));
        await Advance("2026-12-01");
        var sent = Bank.Requests.Count;

        var exit = await Advance("2026-12-01");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WritesSince(sent), Is.EqualTo((string[])
        [
            .. posted.Select(account => AdvanceInterestTests.PostInterest(account.Id)),
            StartJob,
            Move,
        ]));
        Assert.That(Bank.BusinessDate, Is.EqualTo(December.AddDays(1)));
    }

    [Test]
    public async Task A_lost_answer_of_postInterest_that_took_effect_stops_the_advance_and_a_second_one_posts_each_account_once()
    {
        HoldsTo(December);
        var posted = Posted;
        Bank.Interfere = Once(sent => IsInterestOf(sent, posted[9]), FakeBank.Interference.NoResponse(takesEffect: true));

        var first = await Advance("2026-12-01");
        var second = await Advance("2026-12-01");

        Assert.That(first, Is.EqualTo(Command.Failed));
        Assert.That(second, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.InterestRequests[posted[9].Id], Is.EqualTo(2));
        Assert.That(Bank.InterestPostings, Is.EquivalentTo(posted.Select(account => (account.Id, December))));
    }

    [Test]
    public async Task A_lost_answer_of_the_move_that_took_effect_stops_the_advance_and_a_second_one_changes_nothing()
    {
        HoldsTo(Second);
        Bank.Interfere = Once(IsMove, FakeBank.Interference.NoResponse(takesEffect: true));

        var first = await Advance("2026-11-02");
        var sent = Bank.Requests.Count;
        var lines = OutputLines.Length;
        var second = await Advance("2026-11-02");

        Assert.That(first, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("2026-11-03"));
        Assert.That(second, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WritesSince(sent), Is.Empty);
        Assert.That(OutputLines.Skip(lines), Is.EqualTo(new[] { "Nothing was changed." }));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Second.AddDays(1)));
    }

    [Test]
    public async Task A_move_that_never_arrived_is_followed_by_an_advance_that_does_the_work_again_and_moves_once()
    {
        HoldsTo(Second);
        Bank.Interfere = Once(IsMove, FakeBank.Interference.NoResponse(takesEffect: false));

        var first = await Advance("2026-11-02");
        var sent = Bank.Requests.Count;
        var second = await Advance("2026-11-02");

        Assert.That(first, Is.EqualTo(Command.Failed));
        Assert.That(second, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WritesSince(sent), Is.EqualTo(new[] { StartJob, Move }));
        Assert.That(Bank.DateWrites, Has.Count.EqualTo(1));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Second.AddDays(1)));
    }

    [Test]
    public async Task A_refused_executeJob_stops_the_advance_names_the_job_and_moves_nothing()
    {
        HoldsTo(Second);
        Bank.Interfere = sent => FakeBank.Below(sent).StartsWith("/jobs/short-name/ACC_RBAL", StringComparison.Ordinal)
            ? FakeBank.Interference.Refused(404, "error.msg.resource.not.found")
            : null;

        var exit = await Advance("2026-11-02");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("ACC_RBAL").And.Contain("error.msg.resource.not.found"));
        Assert.That(Bank.Requests, Has.None.EqualTo(Move));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Second));
    }
}
