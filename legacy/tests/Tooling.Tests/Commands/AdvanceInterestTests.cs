namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG4 R10: an advance of a date on which interest is due reads every account, page after page, and asks Fineract to
/// post interest on each account that is active and was activated before the date, in the order of their ids.
/// </summary>
public sealed class AdvanceInterestTests : AdvanceFixture
{
    private static readonly DateOnly December = new(2026, 12, 1);

    [SetUp]
    public void JobsOff() => Bank.SwitchJobsOff();

    public static string Page(int offset) => $"GET /savingsaccounts?offset={offset}&limit=200&orderBy=id&sortOrder=ASC";

    public static string PostInterest(long id) => $"POST /savingsaccounts/{id}?command=postInterest";

    private IEnumerable<string> Pages => Enumerable.Range(0, (Bank.Accounts.Count + 199) / 200).Select(page => Page(page * 200));

    private IEnumerable<FakeBank.Account> Posted(DateOnly date) =>
        Bank.Accounts.Values.Where(account => account.Status == 300 && account.ActivatedOn < date).OrderBy(account => account.Id);

    [Test]
    public async Task An_advance_of_the_first_of_December_reads_the_pages_and_posts_each_active_account_activated_before_it_in_the_order_of_ids()
    {
        Bank.Holds(PlansTo(December));
        Bank.BusinessDate = December;
        var posted = Posted(December).ToList();

        var exit = await Advance("2026-12-01");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo((string[])
        [
            .. AdvanceReads,
            .. Pages,
            .. posted.Select(account => PostInterest(account.Id)),
            StartJob,
            ReadJob,
            Move,
        ]));
        Assert.That(Bank.Writes.Where(sent => sent.Uri.Query.Contains("postInterest", StringComparison.Ordinal)).Select(sent => sent.Body), Is.All.Null);
        var closed = Bank.Accounts.Values.Where(account => account.Status == 600).ToList();
        Assert.That(closed, Is.Not.Empty);
        var activatedThatDay = Bank.Accounts.Values.Where(account => account.ActivatedOn == December).ToList();
        foreach (var account in closed.Concat(activatedThatDay))
        {
            Assert.That(Bank.Requests, Has.None.EqualTo(PostInterest(account.Id)), account.ExternalId);
        }
    }

    [Test]
    public async Task The_corporate_accounts_are_posted_like_the_others()
    {
        Bank.Holds(PlansTo(December));
        Bank.BusinessDate = December;
        var corporate = Bank.Accounts.Values.Where(account => account.ProductId == Bank.Products["CNZD"] || account.ProductId == Bank.Products["CUSD"]).ToList();
        Assert.That(corporate, Has.Count.EqualTo(6));

        await Advance("2026-12-01");

        foreach (var account in corporate)
        {
            Assert.That(Bank.InterestRequests.GetValueOrDefault(account.Id), Is.EqualTo(1), account.ExternalId);
        }
    }

    [Test]
    public async Task With_450_accounts_the_list_is_read_in_three_pages_and_each_account_is_posted_once()
    {
        var customer = Bank.AddCustomer(new FakeBank.Customer { ExternalId = "TEST-1", LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = First });
        for (var i = 0; i < 450; i++)
        {
            Bank.AddAccount(new FakeBank.Account
            {
                ExternalId = $"TEST-ACCOUNT-{i}", ClientId = customer.Id, ProductId = Bank.Products["SNZD"], Status = 300,
                SubmittedOn = First, ApprovedOn = First, ActivatedOn = First,
            });
        }

        Bank.BusinessDate = December;

        var exit = await Advance("2026-12-01");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests.Where(request => request.StartsWith("GET /savingsaccounts", StringComparison.Ordinal)), Is.EqualTo(new[] { Page(0), Page(200), Page(400) }));
        Assert.That(Bank.InterestRequests, Has.Count.EqualTo(450));
        Assert.That(Bank.InterestRequests.Values, Is.All.EqualTo(1));
    }

    [Test]
    public async Task An_advance_of_the_first_business_date_reads_the_list_and_posts_nothing()
    {
        Bank.Holds(PlansTo(First));
        Bank.BusinessDate = First;

        var exit = await Advance("2026-11-01");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Does.Contain(Page(0)));
        Assert.That(Bank.InterestRequests, Is.Empty);
        Assert.That(OutputLines, Has.Length.EqualTo(3));
        Assert.That(OutputLines[0], Does.Contain("interest").And.Contain(" 0 "));
    }

    [Test]
    public async Task The_advance_writes_one_line_for_the_interest_with_the_number_of_accounts()
    {
        Bank.Holds(PlansTo(December));
        Bank.BusinessDate = December;
        var count = Posted(December).Count();

        await Advance("2026-12-01");

        Assert.That(OutputLines, Has.Length.EqualTo(3));
        Assert.That(OutputLines[0], Does.Contain("interest").And.Contain($" {count} "));
        Assert.That(OutputLines[1], Does.Contain("ACC_RBAL"));
        Assert.That(OutputLines[2], Does.Contain("2026-12-01").And.Contain("2026-12-02"));
    }
}
