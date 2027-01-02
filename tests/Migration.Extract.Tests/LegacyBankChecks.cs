using System.Globalization;
using System.Text.Json;
using MyBank.Migration.Extract.Tests.Support;
using MyBank.TestSupport.Fineract;

namespace MyBank.Migration.Extract.Tests;

/// <summary>
/// MG4 R31 and MG2 R40: the extract, and its data profile, against a real Fineract that holds a baseline, of either bank, and is quiet. Each check is skipped
/// without the two variables of CH9 R36. They send nothing but GET, and hold no figure of a bank.
/// </summary>
public sealed class LegacyBankChecks
{
    private string _place = null!;
    private Task<Made>? _made;

    /// <summary>One extract of the legacy bank, which the checks share: it takes a minute or more.</summary>
    private sealed record Made(int Exit, string Output, string Error, string Folder)
    {
        public string AsAt => Output.Split('\n')[0]["as-at ".Length..];

        public string LastLine => Output.TrimEnd('\n').Split('\n')[^1];

        public IReadOnlyList<JsonElement> Records(string file) =>
            [.. File.ReadLines(Path.Combine(Folder, file)).Select(line => JsonDocument.Parse(line).RootElement)];
    }

    [OneTimeSetUp]
    public void MakeAPlace() => _place = Directory.CreateTempSubdirectory("mybank-extract-check-").FullName;

    [OneTimeTearDown]
    public void RemoveIt() => Directory.Delete(_place, recursive: true);

    /// <summary>
    /// The members that the extract reads of each answer. One that Fineract may leave out, or give as null, has a
    /// <c>?</c> at its end.
    /// </summary>
    private static IEnumerable<TestCaseData> Shapes()
    {
        static TestCaseData Of(string canned, params string[] members) => new TestCaseData(canned, members).SetArgDisplayNames(canned);
        const string Mapping = "accountingMappings.";
        yield return Of(Canned.BusinessDate, "[].type", "[].date");
        yield return Of(Canned.EveryEntry, "totalFilteredRecords", "pageItems[].transactionDate", "pageItems[].submittedOnDate");
        yield return Of(Canned.NoEntryAfter, "totalFilteredRecords", "pageItems");
        yield return Of(Canned.GlAccounts, "[].id", "[].glCode", "[].name", "[].type.code", "[].usage.code", "[].disabled", "[].manualEntriesAllowed");
        yield return Of(
            Canned.TaxGroups, "[].name", "[].taxAssociations[].startDate", "[].taxAssociations[].taxComponent.name", "[].taxAssociations[].taxComponent.percentage",
            "[].taxAssociations[].taxComponent.creditAccount.glCode");
        yield return Of(
            Canned.Products, "[].id", "[].shortName", "[].name", "[].currency.code", "[].currency.decimalPlaces", "[].nominalAnnualInterestRate",
            "[].interestCompoundingPeriodType.code", "[].interestPostingPeriodType.code", "[].interestCalculationType.code", "[].interestCalculationDaysInYearType.code",
            "[].withHoldTax", "[].allowOverdraft", "[].isDormancyTrackingActive", "[].taxGroup.name?", "[].accountingRule.code");
        yield return Of(
            Canned.Product, Mapping + "savingsReferenceAccount.glCode", Mapping + "overdraftPortfolioControl.glCode", Mapping + "incomeFromFeeAccount.glCode",
            Mapping + "incomeFromPenaltyAccount.glCode", Mapping + "incomeFromInterest.glCode", Mapping + "interestOnSavingsAccount.glCode", Mapping + "writeOffAccount.glCode",
            Mapping + "savingsControlAccount.glCode", Mapping + "transfersInSuspenseAccount.glCode");
        yield return Of(
            Canned.Customers, "totalFilteredRecords", "pageItems[].id", "pageItems[].externalId", "pageItems[].status.code", "pageItems[].legalForm.code", "pageItems[].firstname?",
            "pageItems[].lastname?", "pageItems[].fullname?", "pageItems[].displayName", "pageItems[].activationDate", "pageItems[].timeline.submittedOnDate",
            "pageItems[].timeline.activatedOnDate", "pageItems[].timeline.closedOnDate?");
        yield return Of(Canned.Identifiers, "[].documentType.name", "[].documentKey", "[].status");
        yield return Of(
            Canned.Accounts, "totalFilteredRecords", "pageItems[].id", "pageItems[].externalId", "pageItems[].clientId", "pageItems[].savingsProductId", "pageItems[].currency.code",
            "pageItems[].status.code", "pageItems[].subStatus.code", "pageItems[].timeline.submittedOnDate", "pageItems[].timeline.approvedOnDate?", "pageItems[].timeline.activatedOnDate?",
            "pageItems[].timeline.closedOnDate?", "pageItems[].nominalAnnualInterestRate", "pageItems[].withHoldTax", "pageItems[].allowOverdraft", "pageItems[].taxGroup.name?",
            "pageItems[].lastActiveTransactionDate?", "pageItems[].savingsAmountOnHold?", "pageItems[].summary.accountBalance", "pageItems[].summary.availableBalance",
            "pageItems[].summary.totalDeposits?", "pageItems[].summary.totalWithdrawals?", "pageItems[].summary.totalInterestEarned?", "pageItems[].summary.totalInterestPosted?",
            "pageItems[].summary.totalWithholdTax?", "pageItems[].summary.interestNotPosted?", "pageItems[].summary.lastInterestCalculationDate?",
            "pageItems[].summary.interestPostedTillDate?");
        foreach (var search in new[] { Canned.Transactions, Canned.Holds })
        {
            yield return Of(
                search, "total", "content[].id", "content[].date", "content[].submittedOnDate", "content[].transactionType.code", "content[].entryType", "content[].amount",
                "content[].runningBalance", "content[].reversed", "content[].externalId?", "content[].releaseTransactionId");
        }

        yield return Of(Canned.LatestByDate, "pageItems[].transactionDate");
        yield return Of(Canned.LatestById, "pageItems[].transactionDate", "pageItems[].organizationRunningBalance", "pageItems[].runningBalanceComputed");
        yield return Of(Canned.NoLatest, "totalFilteredRecords", "pageItems");
    }

    [TestCaseSource(nameof(Shapes))]
    public async Task Fineract_answers_in_the_shape_of_the_canned_response(string canned, string[] members)
    {
        using var bank = LegacyBank.Open();

        var (status, body) = await bank.Send(Canned.Request(canned));

        Assert.That(status, Is.EqualTo(200));
        var expected = Canned.Element(canned);
        foreach (var member in members)
        {
            var (seen, known) = (Kinds(body, member.TrimEnd('?')), Kinds(expected, member.TrimEnd('?')));
            if (member.EndsWith('?'))
            {
                Assert.That(seen.Except(Nothing), Is.SubsetOf(known.Except(Nothing)), member);
            }
            else
            {
                Assert.That(seen, Is.EquivalentTo(known), member);
            }
        }
    }

    [Test]
    public async Task An_extract_is_made_and_a_second_is_the_same()
    {
        using var bank = LegacyBank.Open();

        var first = await Extract(bank);
        var second = await Make(bank, "second");

        Assert.That(second.Exit, Is.Zero, second.Error);
        Assert.That(second.LastLine, Is.EqualTo(first.LastLine));
        Assert.That(await File.ReadAllBytesAsync(Path.Combine(second.Folder, "extract.json")), Is.EqualTo(await File.ReadAllBytesAsync(Path.Combine(first.Folder, "extract.json"))));
    }

    [TestCase("customers.jsonl", "/clients?limit=1")]
    [TestCase("accounts.jsonl", "/savingsaccounts?limit=1")]
    public async Task There_are_as_many_records_as_Fineract_says_that_it_holds(string file, string list)
    {
        using var bank = LegacyBank.Open();
        var made = await Extract(bank);

        var body = await Get(bank, list);

        Assert.That(made.Records(file), Has.Count.EqualTo(body.GetProperty("totalFilteredRecords").GetInt32()));
    }

    [Test]
    public async Task The_first_the_middle_and_the_last_account_have_the_figures_of_a_read_of_the_one_account()
    {
        using var bank = LegacyBank.Open();
        var accounts = (await Extract(bank)).Records("accounts.jsonl");

        foreach (var record in new[] { accounts[0], accounts[accounts.Count / 2], accounts[^1] })
        {
            var number = record.GetProperty("externalId").GetString();
            var account = await Get(bank, $"/savingsaccounts/external-id/{number}");
            var summary = account.GetProperty("summary");
            Assert.That(record.GetProperty("accountBalance").GetString(), Is.EqualTo(Digits(summary, "accountBalance")), number);
            Assert.That(record.GetProperty("savingsAmountOnHold").GetString(), Is.EqualTo(Digits(account, "savingsAmountOnHold")), number);
            Assert.That(record.GetProperty("interestNotPosted").GetString(), Is.EqualTo(Digits(summary, "interestNotPosted")), number);
        }
    }

    [Test]
    public async Task Every_active_account_has_interest_as_at_the_date_or_no_date_and_a_figure_of_zero()
    {
        using var bank = LegacyBank.Open();
        var made = await Extract(bank);

        var active = made.Records("accounts.jsonl").Where(account => account.GetProperty("status").GetString() == "savingsAccountStatusType.active").ToList();

        Assert.That(active, Is.Not.Empty);
        foreach (var account in active)
        {
            var date = account.GetProperty("lastInterestCalculationDate").GetString();
            Assert.That(
                date == made.AsAt || (date is null && Number(account.GetProperty("interestNotPosted").GetString()!) == 0m), Is.True, account.GetRawText());
        }
    }

    [Test]
    public async Task Every_GL_account_has_the_figure_of_Fineracts_trial_balance_or_none_where_that_has_no_row()
    {
        using var bank = LegacyBank.Open();
        var made = await Extract(bank);

        var rows = (await Get(bank, $"/runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate={made.AsAt}&genericResultSet=false"))
            .EnumerateArray()
            .ToDictionary(row => row.GetProperty("glcode").GetString()!, row => row.GetProperty(row.GetProperty("debit").ValueKind == JsonValueKind.Null ? "credit" : "debit").GetDecimal());

        Assert.That(rows, Is.Not.Empty);
        Assert.That(
            made.Records("gl-accounts.jsonl").Select(account => (account.GetProperty("glCode").GetString(), account.GetProperty("runningBalance").GetString() is { } figure ? Number(figure) : (decimal?)null)),
            Is.EqualTo(made.Records("gl-accounts.jsonl").Select(account => account.GetProperty("glCode").GetString()!).Select(code => (code, rows.TryGetValue(code, out var figure) ? figure : (decimal?)null))));
    }

    /// <summary>MG2 R40: the profile says how many lines each file has, and that every number of the bank is free of the new core's.</summary>
    [Test]
    public async Task Two_profiles_of_an_extract_are_the_same_and_the_new_cores_numbers_are_free()
    {
        using var bank = LegacyBank.Open();
        var made = await Extract(bank);

        var (first, second) = (await Profile(made, "first.txt"), await Profile(made, "second.txt"));

        Assert.That(await File.ReadAllBytesAsync(second), Is.EqualTo(await File.ReadAllBytesAsync(first)));
        var lines = await File.ReadAllLinesAsync(first);
        Assert.That(
            lines.Where(line => line.StartsWith("records ", StringComparison.Ordinal)),
            Is.EqualTo(Directory.EnumerateFiles(made.Folder, "*.jsonl").Order(StringComparer.Ordinal).Select(file => $"records {Path.GetFileName(file)} {File.ReadLines(file).Count()}")));
        Assert.That(lines, Does.Contain("findings customer-number-issued 0").And.Contain("findings account-number-issued 0"));
    }

    private async Task<string> Profile(Made made, string name)
    {
        var file = Path.Combine(_place, name);
        await using var output = new StringWriter { NewLine = "\n" };
        await using var error = new StringWriter { NewLine = "\n" };
        var exit = await LegacySideVerb.All.Single(verb => verb.Name == "profile").Run([made.Folder, file], _ => null, output, error, TimeProvider.System);
        Assert.That(exit, Is.Zero, error.ToString());
        await TestContext.Out.WriteAsync(output.ToString());
        return file;
    }

    private static readonly string[] Nothing = ["missing", nameof(JsonValueKind.Null)];

    private async Task<Made> Extract(LegacyBank bank)
    {
        var made = await (_made ??= Make(bank, "first"));
        Assert.That(made.Exit, Is.Zero, made.Error);
        return made;
    }

    private async Task<Made> Make(LegacyBank bank, string name)
    {
        var variables = new Dictionary<string, string?>
        {
            [ExtractFixture.BaseUrl] = bank.Address,
            [ExtractFixture.Tenant] = LegacyBank.Tenant,
            [ExtractFixture.User] = LegacyBank.User,
            [ExtractFixture.Password] = bank.Password,
        };
        var folder = Path.Combine(_place, name);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        var exit = await LegacySideVerb.All.Single(verb => verb.Name == "extract").Run([folder], variables.GetValueOrDefault, output, error, TimeProvider.System);
        await TestContext.Out.WriteAsync(output.ToString());
        return new Made(exit, output.ToString(), error.ToString(), folder);
    }

    private static async Task<JsonElement> Get(LegacyBank bank, string path)
    {
        var (status, body) = await bank.Send(path);
        Assert.That(status, Is.EqualTo(200), path);
        return body;
    }

    private static decimal Number(string figure) => decimal.Parse(figure, CultureInfo.InvariantCulture);

    /// <summary>The digits of a figure as Fineract sent them, or null when it sent none.</summary>
    private static string? Digits(JsonElement element, string member) =>
        element.TryGetProperty(member, out var figure) && figure.ValueKind != JsonValueKind.Null ? figure.GetRawText() : null;

    /// <summary>The JSON types at a path: <c>a.b</c> goes into a member, and <c>a[]</c> into each element.</summary>
    private static IReadOnlyList<string> Kinds(JsonElement element, string path)
    {
        if (path.Length == 0)
        {
            return [element.ValueKind is JsonValueKind.True or JsonValueKind.False ? "Boolean" : element.ValueKind.ToString()];
        }

        if (path.StartsWith("[]", StringComparison.Ordinal))
        {
            return [.. element.EnumerateArray().SelectMany(item => Kinds(item, path[2..].TrimStart('.'))).Distinct()];
        }

        var end = path.IndexOfAny(['.', '[']);
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(end < 0 ? path : path[..end], out var member)
            ? Kinds(member, end < 0 ? string.Empty : path[end..].TrimStart('.'))
            : ["missing"];
    }
}
