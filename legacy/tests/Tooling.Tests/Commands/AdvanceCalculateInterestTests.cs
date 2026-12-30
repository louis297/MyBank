namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// MG4 R12, LG4 R7, R14 and R16: an advance that is asked, by the word <c>calculate-interest</c>, to have Fineract work
/// out the interest of every active account as at the date it ends, before the job and the move.
/// </summary>
public sealed class AdvanceCalculateInterestTests : AdvanceFixture
{
    private const string Word = "calculate-interest";
    private const string Conflict = "error.msg.platform.service.query.conflict";

    private static readonly DateOnly Fifth = new(2026, 11, 5);
    private static readonly DateOnly December = new(2026, 12, 1);

    [SetUp]
    public void JobsOff() => Bank.SwitchJobsOff();

    public static string CalculateInterest(long id) => $"POST /savingsaccounts/{id}?command=calculateInterest";

    private static bool IsCalculateInterest(string request) => request.EndsWith("?command=calculateInterest", StringComparison.Ordinal);

    /// <summary>Four active accounts, of which one was activated on the date advanced, one that is closed and one that was never approved.</summary>
    private List<FakeBank.Account> SixAccounts(DateOnly date)
    {
        var customer = Bank.AddCustomer(new FakeBank.Customer { ExternalId = "TEST-1", LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = First });
        var accounts = new List<FakeBank.Account>();
        void Add(int status, DateOnly? activated, DateOnly? closed = null)
        {
            accounts.Add(Bank.AddAccount(new FakeBank.Account
            {
                ExternalId = $"TEST-ACCOUNT-{accounts.Count}", ClientId = customer.Id, ProductId = Bank.Products["SNZD"], Status = status,
                SubmittedOn = First, ApprovedOn = activated, ActivatedOn = activated, ClosedOn = closed,
            }));
        }

        Add(300, First);
        Add(600, First, First.AddDays(1));
        Add(300, First);
        Add(100, null);
        Add(300, First);
        Add(300, date);
        foreach (var account in accounts.Where(account => account.Status == 300))
        {
            Bank.AddTransaction(account, FakeBank.Deposit, 100m, account.ActivatedOn!.Value, $"TEST-REF-{account.Id}");
        }

        Bank.BusinessDate = date;
        return accounts;
    }

    private static IEnumerable<string> OfActive(IEnumerable<FakeBank.Account> accounts) =>
        accounts.Where(account => account.Status == 300).OrderBy(account => account.Id).Select(account => CalculateInterest(account.Id));

    [Test]
    public async Task With_the_word_each_active_account_is_asked_in_the_order_of_the_list_before_the_job_and_the_move()
    {
        var accounts = SixAccounts(Fifth);

        var exit = await Advance("2026-11-05", Word);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(OfActive(accounts).ToList(), Has.Count.EqualTo(4));
        Assert.That(Bank.Requests, Is.EqualTo((string[])
        [
            .. AdvanceReads,
            AdvanceInterestTests.Page(0),
            .. OfActive(accounts),
            StartJob,
            ReadJob,
            Move,
        ]));
        Assert.That(Bank.Writes.Where(sent => sent.Uri.Query.Contains("calculateInterest", StringComparison.Ordinal)).Select(sent => sent.Body), Is.All.Null);
        Assert.That(accounts.Where(account => account.Status == 300).Select(account => account.InterestAsAt), Is.All.EqualTo(Fifth));
        Assert.That(OutputLines, Has.Length.EqualTo(3));
        Assert.That(OutputLines[0], Does.Contain("interest").And.Contain(" 4 ").And.Contain("2026-11-05"));
        Assert.That(OutputLines[1], Does.Contain("ACC_RBAL"));
    }

    [Test]
    public async Task On_a_date_on_which_interest_is_due_it_is_posted_first_and_the_list_is_read_once()
    {
        SixAccounts(December);

        var exit = await Advance("2026-12-01", Word);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        var requests = Bank.Requests.ToList();
        Assert.That(requests.Count(request => request.StartsWith("GET /savingsaccounts", StringComparison.Ordinal)), Is.EqualTo(1));
        var posted = requests.FindLastIndex(request => request.EndsWith("?command=postInterest", StringComparison.Ordinal));
        Assert.That(requests.Count(request => request.EndsWith("?command=postInterest", StringComparison.Ordinal)), Is.EqualTo(3), "the one activated on the date is posted nothing");
        Assert.That(requests.Count(IsCalculateInterest), Is.EqualTo(4));
        Assert.That(requests.FindIndex(IsCalculateInterest), Is.GreaterThan(posted));
        Assert.That(OutputLines, Has.Length.EqualTo(4));
    }

    [Test]
    public async Task Without_the_word_no_account_is_asked_and_no_line_says_so()
    {
        SixAccounts(Fifth);

        var exit = await Advance("2026-11-05");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo((string[])[.. AdvanceReads, StartJob, ReadJob, Move]));
        Assert.That(Output.ToString(), Does.Not.Contain("interest"));
    }

    [Test]
    public async Task A_refusal_stops_the_advance_and_the_same_advance_again_asks_every_account_again()
    {
        var active = SixAccounts(Fifth).Where(account => account.Status == 300).ToList();
        var refuse = true;
        Bank.Interfere = sent => refuse && FakeBank.Below(sent) == $"/savingsaccounts/{active[2].Id}?command=calculateInterest"
            ? FakeBank.Interference.Refused(409, Conflict)
            : null;

        var first = await Advance("2026-11-05", Word);

        Assert.That(first, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(active[2].Id.ToString(System.Globalization.CultureInfo.InvariantCulture)).And.Contain(Conflict));
        Assert.That(Bank.Requests[^1], Is.EqualTo(CalculateInterest(active[2].Id)));
        Assert.That(Bank.Requests, Has.None.EqualTo(StartJob));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Fifth));

        refuse = false;
        var sent = Bank.Requests.Count;
        var second = await Advance("2026-11-05", Word);

        Assert.That(second, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests.Skip(sent).Where(IsCalculateInterest), Is.EqualTo(OfActive(active)));
        Assert.That(Bank.BusinessDate, Is.EqualTo(Fifth.AddDays(1)));
    }

    [Test]
    public async Task A_date_advanced_already_sends_only_the_two_reads_and_says_that_this_run_worked_out_no_interest()
    {
        SixAccounts(Fifth);
        Bank.BusinessDate = Fifth.AddDays(1);

        var exit = await Advance("2026-11-05", Word);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo(AdvanceReads));
        Assert.That(OutputLines, Has.Length.EqualTo(1));
        Assert.That(OutputLines[0], Does.StartWith("Nothing was changed").And.Contain("interest").And.Contain("not worked out by this run"));
    }

    [TestCase("interest", null)]
    [TestCase(Word, "migration")]
    [TestCase(Word, Word)]
    public async Task Any_other_word_after_the_date_is_a_wrong_argument(string word, string? another)
    {
        var exit = await Advance(another is null ? ["2026-11-05", word] : ["2026-11-05", word, another]);

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain($"One argument too many: {another ?? word}").And.Contain($"advance <business date> [{Word}]"));
        Assert.That(Network.Sent, Is.Empty);
    }
}
