using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG5 R24: the live checks of LG5. They run against a Fineract that is quiet: one that <c>rebuild</c> built, or one
/// whose open date has nothing booked on it, only when <c>MYBANK_LEGACY_TEST_FINERACT</c> holds the address it listens
/// at. Each uses the real client. None writes.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ReportLiveChecks
{
    /// <summary>
    /// R19: the SHA-256 of the text of the baseline's report, from a baseline that <c>rebuild</c> built. A change to the
    /// tooling that moves it has changed the baseline or the form, and changes it here in the same commit.
    /// </summary>
    public const string Baseline = "da348fd0ce5f2dfa223ef604ebe258a615f0d47fdcae883a462ebf1df3f97371";

    private static readonly DateOnly LastOfTheStretch = new(2026, 12, 5);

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

    private async Task<DateOnly> CloseOfBusiness()
    {
        var dates = await Get("/businessdate");
        return Json.Date(dates.EnumerateArray().First(entry => Json.Text(entry, "type") == "COB_DATE"), "date")!.Value;
    }

    private async Task<List<JsonElement>> TrialBalance(DateOnly closed) =>
        [.. (await Get($"/runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate={BusinessDates.Text(closed)}&genericResultSet=false")).EnumerateArray()];

    [Test]
    public async Task The_report_made_by_the_code_of_report_is_not_refused_and_each_of_its_eight_checks_agrees()
    {
        var report = await Reporting.Make(_client);

        var differing = string.Join(Environment.NewLine, report.Checks.Where(check => !check.Agrees).Select(check => check.Explanation));
        Assert.That(report.Checks, Has.Count.EqualTo(8));
        Assert.That(report.Checks.Select(check => check.Line), Has.All.EndWith(" agrees"), differing);
    }

    [Test]
    public async Task Every_row_of_Fineracts_report_has_the_four_names_one_figure_and_a_glcode_of_the_chart()
    {
        var rows = await TrialBalance(await CloseOfBusiness());

        foreach (var row in rows)
        {
            Assert.That(row.EnumerateObject().Select(field => field.Name), Is.EquivalentTo(new[] { "glcode", "name", "debit", "credit" }), row.GetRawText());
            Assert.That(new[] { row.GetProperty("debit"), row.GetProperty("credit") }.Count(figure => figure.ValueKind == JsonValueKind.Number), Is.EqualTo(1), row.GetRawText());
            Assert.That(ReferenceData.GlAccounts.Select(account => account.Code), Has.Member(row.GetProperty("glcode").GetString()));
        }
    }

    [Test]
    public async Task For_each_GL_account_with_a_row_the_latest_journal_entry_has_its_running_balance()
    {
        var closed = await CloseOfBusiness();
        var ids = (await Get("/glaccounts")).EnumerateArray().ToDictionary(account => account.GetProperty("glCode").GetString()!, account => account.GetProperty("id").GetInt64());

        foreach (var row in await TrialBalance(closed))
        {
            var code = row.GetProperty("glcode").GetString()!;
            var page = await Get(
                $"/journalentries?glAccountId={ids[code]}&toDate={BusinessDates.Text(closed)}&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true");
            var entry = page.GetProperty("pageItems").EnumerateArray().Single();
            Assert.That(entry.GetProperty("runningBalanceComputed").GetBoolean(), Is.True, code);
        }
    }

    [Test]
    public async Task No_account_has_an_interest_date_after_the_close_of_business_date()
    {
        var closed = await CloseOfBusiness();
        var later = new List<string>();
        for (var offset = 0; ; offset += 200)
        {
            var page = await Get($"/savingsaccounts?offset={offset}&limit=200&orderBy=id&sortOrder=ASC");
            var accounts = page.GetProperty("pageItems").EnumerateArray().ToList();
            later.AddRange(
                from account in accounts
                where Json.Date(Json.Property(account, "summary"), "lastInterestCalculationDate") > closed
                select Json.Held(account, "externalId"));
            if (accounts.Count == 0 || offset + accounts.Count >= page.GetProperty("totalFilteredRecords").GetInt32())
            {
                break;
            }
        }

        Assert.That(later, Is.Empty);
    }

    [Test]
    public async Task On_the_baseline_the_SHA_256_of_the_reports_text_is_the_figure_the_check_holds()
    {
        if (await CloseOfBusiness() != LastOfTheStretch)
        {
            Assert.Ignore("The close-of-business date is not 2026-12-05, the last business date of the stretch: this is not the baseline.");
            return;
        }

        var report = await Reporting.Make(_client);

        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(report.Text))), Is.EqualTo(Baseline));
    }

    [Test]
    public async Task A_report_that_does_not_exist_is_a_refusal_404_resource_not_found()
    {
        var refusal = (Refusal)await _client.Send(HttpMethod.Get, "/runreports/No%20Such%20Report");

        Assert.That((refusal.Status, refusal.Code), Is.EqualTo((404, "error.msg.resource.not.found")));
    }
}
