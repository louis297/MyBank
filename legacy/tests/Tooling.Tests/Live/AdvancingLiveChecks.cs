using System.Text.Json;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG4 R23: the live checks of LG4. They run against a Fineract that <c>rebuild</c> built, or that <c>open</c> opened
/// and in which every business date before the one it has was booked and advanced, only when
/// <c>MYBANK_LEGACY_TEST_FINERACT</c> holds the address it listens at. Each uses the real client. None writes.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class AdvancingLiveChecks
{
    private static readonly DateOnly First = BankInput.Default.FirstBusinessDate;
    private static readonly DateOnly December = new(2026, 12, 1);

    private SocketsHttpHandler _network = null!;
    private FineractClient _client = null!;

    [SetUp]
    public void FindFineract()
    {
        var origin = LiveChecks.AddressOrSkip(LiveChecks.DefaultBank);
        _network = new SocketsHttpHandler();
        _client = new FineractClient(
            _network, TimeProvider.System, new Uri(origin, "/fineract-provider/api/v1"), "default", "mifos", LiveChecks.StoreApiPassword());
    }

    [TearDown]
    public void Close() => _network?.Dispose();

    private async Task<JsonElement> Get(string path) => ((Answer)await _client.Send(HttpMethod.Get, path)).Body;

    /// <summary>Fineract's business date and close-of-business date.</summary>
    private async Task<(DateOnly? Business, DateOnly? CloseOfBusiness)> Dates()
    {
        var dates = (await Get("/businessdate")).EnumerateArray().ToList();
        DateOnly? Of(string type) => Json.Date(dates.FirstOrDefault(entry => Json.Text(entry, "type") == type), "date");
        return (Of("BUSINESS_DATE"), Of("COB_DATE"));
    }

    [Test]
    public async Task No_job_is_on_and_the_list_has_ACC_RBAL()
    {
        var jobs = Job.List(await Get("/jobs"));

        Assert.That(jobs.Where(job => job.Active).Select(job => job.ShortName), Is.Empty);
        Assert.That(jobs.Select(job => job.ShortName), Has.Member("ACC_RBAL"));
    }

    [Test]
    public async Task The_business_date_is_not_before_the_first_and_the_close_of_business_date_is_the_day_before_it()
    {
        var (business, closeOfBusiness) = await Dates();

        Assert.That(business, Is.Not.Null.And.GreaterThanOrEqualTo(First));
        Assert.That(closeOfBusiness, Is.EqualTo(business!.Value.AddDays(-1)));
    }

    [Test]
    public async Task Once_a_date_was_closed_the_latest_run_of_ACC_RBAL_is_a_success_and_the_latest_journal_entry_has_its_running_balance()
    {
        var (_, closeOfBusiness) = await Dates();
        if (closeOfBusiness is not { } closed || closed < First)
        {
            Assert.Ignore("No business date of the bank is closed yet.");
            return;
        }

        var job = Job.Read(await Get("/jobs/short-name/ACC_RBAL"));
        var page = await Get(
            $"/journalentries?toDate={BusinessDates.Text(closed)}&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true");
        var entry = page.GetProperty("pageItems").EnumerateArray().Single();

        Assert.That(job.Status, Is.EqualTo("success"));
        Assert.That(entry.GetProperty("runningBalanceComputed").GetBoolean(), Is.True);
    }

    [Test]
    public async Task Once_the_first_of_December_was_closed_the_first_ordinary_account_has_one_interest_posting_of_5_29_and_one_tax_of_0_93()
    {
        var (_, closeOfBusiness) = await Dates();
        if (closeOfBusiness is not { } closed || closed < December)
        {
            Assert.Ignore("2026-12-01 is not closed yet.");
            return;
        }

        var search = await Get(
            "/savingsaccounts/external-id/99-0001-0000037-000/transactions/search?fromDate=2026-12-01&toDate=2026-12-01&dateFormat=yyyy-MM-dd&locale=en&limit=200");
        var entries = search.GetProperty("content").EnumerateArray().ToList();
        List<JsonElement> Of(string code) =>
            [.. entries.Where(entry => entry.GetProperty("transactionType").GetProperty("code").GetString() == code)];

        var interest = Of("savingsAccountTransactionType.interestPosting");
        var tax = Of("savingsAccountTransactionType.withholdTax");
        Assert.That(interest.Select(entry => (entry.GetProperty("amount").GetDecimal(), entry.GetProperty("reversed").GetBoolean())), Is.EqualTo(new[] { (5.29m, false) }));
        Assert.That(tax.Select(entry => (entry.GetProperty("amount").GetDecimal(), entry.GetProperty("reversed").GetBoolean())), Is.EqualTo(new[] { (0.93m, false) }));
    }

    [TestCase("99-0001-0000002-000")]
    [TestCase("99-0001-0000002-001")]
    [TestCase("99-0001-0000010-000")]
    [TestCase("99-0001-0000010-001")]
    [TestCase("99-0001-0000029-000")]
    [TestCase("99-0001-0000029-001")]
    public async Task A_corporate_account_has_no_interest_posted(string number)
    {
        var account = await Get($"/savingsaccounts/external-id/{number}");

        var posted = Json.Decimal(Json.Property(account, "summary"), "totalInterestPosted");
        Assert.That(posted ?? 0m, Is.EqualTo(0m));
    }

    [Test]
    public async Task A_job_no_job_has_is_a_refusal_404_resource_not_found()
    {
        var refusal = (Refusal)await _client.Send(HttpMethod.Get, "/jobs/short-name/NOSUCH");

        Assert.That((refusal.Status, refusal.Code), Is.EqualTo((404, "error.msg.resource.not.found")));
    }
}
