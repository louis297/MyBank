using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG5 R1 to R6, R22: making the control report, one operation of the tooling. It reads Fineract through its API, one
/// request at a time and every one a GET, and makes the report of what Fineract answered and of nothing else. It
/// knows nothing of the generator (R2). Fineract's ids are taken from the answers of the same run and written nowhere.
/// </summary>
public static class Reporting
{
    /// <summary>R6: the most entries a page of a list or of a search is asked for.</summary>
    public const int PageSize = 200;

    /// <summary>Reads Fineract and makes the report, or refuses it.</summary>
    public static async Task<ControlReport> Make(FineractClient client) => ControlReport.Make(await Read(client));

    /// <summary>R5: what is read, in this order.</summary>
    internal static async Task<ReportFigures> Read(FineractClient client)
    {
        var asAt = await ReadAsAt(client);
        await LookForAnEntryAfter(client, asAt);
        var glAccounts = await ReadGlAccounts(client);
        var products = await ReadProducts(client);
        var customers = await ReadPages(client, offset => $"/clients?offset={offset}&limit={PageSize}&orderBy=id&sortOrder=ASC", Lists);
        foreach (var customer in customers)
        {
            LookAtTimeline(customer, asAt, Json.Text(customer, "externalId") is { } number ? $"the customer {number}" : $"the customer with Fineract's id {Json.Held(customer, "id")}");
        }

        var reported = new List<ReportedCustomer>();
        foreach (var customer in customers)
        {
            reported.Add(ReadCustomer(customer) with { HasTaxNumber = await HasTaxNumber(client, customer) });
        }

        var listed = await ReadPages(client, offset => $"/savingsaccounts?offset={offset}&limit={PageSize}&orderBy=id&sortOrder=ASC", Lists);
        foreach (var entry in listed)
        {
            LookAtTimeline(entry, asAt, Named(entry));
        }

        var accounts = new List<ReportedAccount>();
        foreach (var entry in listed)
        {
            var id = Json.Long(entry, "id") ?? throw new ToolingException("Fineract lists an account with no id.");
            var transactions = await ReadPages(client, page => $"/savingsaccounts/{id}/transactions/search?offset={page}&limit={PageSize}&orderBy=id&sortOrder=ASC", Searches);
            var read = transactions.Select(transaction => ReadTransaction(transaction, Named(entry))).ToList();
            if (read.FirstOrDefault(transaction => transaction.Date > asAt) is { } later)
            {
                throw NotQuiet($"{Named(entry)} has a transaction {later.Kind} dated {BusinessDates.Text(later.Date)}", asAt);
            }

            accounts.Add(ReadAccount(entry, products, read));
        }

        var trialBalance = await ReadTrialBalance(client, asAt);
        var latest = new List<LatestEntry>();
        foreach (var account in ReferenceData.GlAccounts)
        {
            if (await ReadLatestEntry(client, account.Code, glAccounts[account.Code].Id, asAt) is { } entry)
            {
                latest.Add(entry);
            }
        }

        return new ReportFigures(
            asAt,
            reported,
            accounts,
            [.. glAccounts.Select(account => new ReportedGlAccount(account.Key, account.Value.Type))],
            trialBalance,
            latest);
    }

    /// <summary>R4: the first journal entry dated after <c>D</c>. A Fineract that holds one is not quiet.</summary>
    private static async Task LookForAnEntryAfter(FineractClient client, DateOnly asAt)
    {
        var page = await Requests.Get(
            client, $"/journalentries?fromDate={BusinessDates.Text(asAt.AddDays(1))}&dateFormat={BusinessDates.DateFormat}&locale=en&limit=1");
        if (Json.Long(page, "totalFilteredRecords") is > 0)
        {
            var entry = Json.Property(page, "pageItems") is { ValueKind: JsonValueKind.Array } items ? items.EnumerateArray().FirstOrDefault() : default;
            var date = Json.Date(entry, "transactionDate") is { } dated ? BusinessDates.Text(dated) : "after it";
            throw NotQuiet($"it holds a journal entry of {Json.Held(entry, "glAccountCode")} dated {date}", asAt);
        }
    }

    /// <summary>R4: a customer or an account whose <c>timeline</c> holds a date after <c>D</c> makes a Fineract that is not quiet.</summary>
    private static void LookAtTimeline(JsonElement entry, DateOnly asAt, string named)
    {
        if (Json.Property(entry, "timeline") is not { ValueKind: JsonValueKind.Object } timeline)
        {
            return;
        }

        foreach (var field in timeline.EnumerateObject())
        {
            if (Json.Date(timeline, field.Name) is { } date && date > asAt)
            {
                throw NotQuiet($"{named} has the date {BusinessDates.Text(date)} in its timeline, as {field.Name}", asAt);
            }
        }
    }

    /// <summary>R4: the refusal of a Fineract that holds something dated after <c>D</c>, which names what was found.</summary>
    private static ReportRefused NotQuiet(string found, DateOnly asAt) => new(
        $"Fineract is not quiet: {found}, after {BusinessDates.Text(asAt)}, the latest business date it has closed. " +
        "Fineract says most of what it holds of an account as it stands now, so the report is made after an advance " +
        "and before the next business date is booked.");

    /// <summary>
    /// R14: Fineract's id and type of each GL account, by <c>glCode</c>. Fineract's list must be exactly the sixteen
    /// GL accounts of the chart.
    /// </summary>
    private static async Task<Dictionary<string, (long Id, GlAccountType Type)>> ReadGlAccounts(FineractClient client)
    {
        var listed = await Requests.Get(client, "/glaccounts");
        var accounts = new Dictionary<string, (long Id, GlAccountType Type)>();
        foreach (var account in listed.ValueKind == JsonValueKind.Array ? listed.EnumerateArray() : Enumerable.Empty<JsonElement>())
        {
            var code = Json.Text(account, "glCode") ?? throw new ToolingException($"Fineract lists a GL account with no glCode: {account.GetRawText()}");
            if (ReferenceData.GlAccounts.All(chart => chart.Code != code))
            {
                throw new ReportRefused($"Fineract holds the GL account {code}, which the chart of accounts does not have. The report is made of a Fineract that holds the sixteen GL accounts of the chart, and no other.");
            }

            var id = Json.Long(account, "id") ?? throw new ToolingException($"Fineract lists the GL account {code} with no id.");
            var type = Json.Long(Json.Property(account, "type"), "id") is { } typeId && Enum.IsDefined((GlAccountType)typeId)
                ? (GlAccountType)typeId
                : throw new ToolingException($"Fineract lists the GL account {code} with the type {Json.Held(account, "type")}, which is none of the five.");
            if (!accounts.TryAdd(code, (id, type)))
            {
                throw new ReportRefused($"Fineract holds two GL accounts {code}.");
            }
        }

        var missing = ReferenceData.GlAccounts.Where(chart => !accounts.ContainsKey(chart.Code)).Select(chart => chart.Code).ToList();
        return missing.Count == 0
            ? accounts
            : throw new ReportRefused($"Fineract holds no GL account {string.Join(" and no GL account ", missing)} of the chart. load comes first: it loads the reference data.");
    }

    /// <summary>
    /// R14: the rows of Fineract's report <c>Trial Balance Table</c>, for the office 1, from the opening date of the
    /// office to <c>D</c>. Whether each row is one the chart has, with one figure, the report itself sees to.
    /// </summary>
    private static async Task<IReadOnlyList<TrialBalanceRow>> ReadTrialBalance(FineractClient client, DateOnly asAt)
    {
        var path = $"/runreports/Trial%20Balance%20Table?R_officeId={ReferenceData.OfficeId}&R_startDate={BusinessDates.Text(ReferenceData.OfficeOpeningDate)}" +
            $"&R_endDate={BusinessDates.Text(asAt)}&genericResultSet=false";
        var rows = await client.Send(HttpMethod.Get, path) switch
        {
            Answer answer => answer.Body,
            Refusal refusal => throw new ToolingException($"Fineract refused to run its report Trial Balance Table. Reading GET {path}: {refusal}"),
            _ => throw new InvalidOperationException(),
        };
        if (rows.ValueKind != JsonValueKind.Array)
        {
            throw new ToolingException($"Fineract's report Trial Balance Table answered {rows.ValueKind}, not an array of rows.");
        }

        return [.. rows.EnumerateArray().Select(row => new TrialBalanceRow(
            Json.Text(row, "glcode") ?? throw new ToolingException($"Fineract's report Trial Balance Table has a row with no glcode: {row.GetRawText()}"),
            Json.Decimal(row, "debit"),
            Json.Decimal(row, "credit")))];
    }

    /// <summary>
    /// R15, MG6 R37: the journal entry of a GL account that is latest by date among those dated up to <c>D</c>, and has
    /// the highest id among those of that date, with its running balance, which counts only when
    /// <c>runningBalanceComputed</c> is true. In a bank with back-dated entries the entry with the highest id of all
    /// carries another balance (LG6 R43, R81). Null when the account has no such entry.
    /// </summary>
    private static async Task<LatestEntry?> ReadLatestEntry(FineractClient client, string code, long id, DateOnly asAt)
    {
        const string One = $"dateFormat={BusinessDates.DateFormat}&locale=en&limit=1";
        var latest = await First($"/journalentries?glAccountId={id}&toDate={BusinessDates.Text(asAt)}&{One}&orderBy=entry_date&sortOrder=DESC");
        if (latest.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var date = BusinessDates.Text(Json.Date(latest, "transactionDate") ?? throw new ToolingException($"Fineract gives a journal entry of {code} no date."));
        var entry = await First($"/journalentries?glAccountId={id}&fromDate={date}&toDate={date}&{One}&orderBy=id&sortOrder=DESC&runningBalance=true");
        return new LatestEntry(code, Json.Bool(entry, "runningBalanceComputed") == true ? Json.Decimal(entry, "organizationRunningBalance") : null);

        async Task<JsonElement> First(string path) =>
            Json.Property(await Requests.Get(client, path), "pageItems") is { ValueKind: JsonValueKind.Array } items ? items.EnumerateArray().FirstOrDefault() : default;
    }

    /// <summary>MG6 R34: whether a customer has an identifier of the type under which Fineract holds a tax number, whatever its text.</summary>
    private static async Task<bool> HasTaxNumber(FineractClient client, JsonElement customer)
    {
        var id = Json.Long(customer, "id") ?? throw new ToolingException("Fineract lists a customer with no id.");
        var identifiers = await Requests.Get(client, $"/clients/{id}/identifiers");
        return identifiers.ValueKind == JsonValueKind.Array
            && identifiers.EnumerateArray().Any(identifier => Json.Text(Json.Property(identifier, "documentType"), "name") == ReferenceData.TaxNumberType);
    }

    /// <summary>
    /// R3: <c>D</c>, the latest business date Fineract has closed: the date of the entry <c>COB_DATE</c>. A Fineract
    /// with none is refused.
    /// </summary>
    private static async Task<DateOnly> ReadAsAt(FineractClient client) =>
        await BusinessDates.ReadClosed(client)
            ?? throw new ReportRefused(
                "Fineract has no close-of-business date: it has no business date, and has closed none. open comes first: " +
                "it sets the first business date. The report is made of the business date Fineract closed last.");

    /// <summary>R9: the short name of each product, by Fineract's id.</summary>
    private static async Task<Dictionary<long, string>> ReadProducts(FineractClient client)
    {
        var products = await Requests.Get(client, "/savingsproducts");
        return products.ValueKind != JsonValueKind.Array
            ? []
            : products.EnumerateArray()
                .Where(product => Json.Text(product, "shortName") is not null && Json.Long(product, "id") is not null)
                .ToDictionary(product => Json.Long(product, "id")!.Value, product => Json.Text(product, "shortName")!);
    }

    /// <summary>R6: where a page holds its entries and its total, and whether <c>offset</c> counts pages or entries.</summary>
    private sealed record PageShape(string Entries, string Total, bool OffsetCountsPages);

    private static readonly PageShape Lists = new("pageItems", "totalFilteredRecords", OffsetCountsPages: false);

    private static readonly PageShape Searches = new("content", "total", OffsetCountsPages: true);

    /// <summary>
    /// R6: reads a list page after page until it holds as many entries as the answer's total says. A total that
    /// changes, a page that brings an entry twice, or one that brings none before the total is reached, means that
    /// Fineract was written to while it was read.
    /// </summary>
    private static async Task<List<JsonElement>> ReadPages(FineractClient client, Func<int, string> pathAt, PageShape shape)
    {
        var entries = new List<JsonElement>();
        var ids = new HashSet<long>();
        long? total = null;
        for (var page = 0; ; page++)
        {
            var path = pathAt(shape.OffsetCountsPages ? page : page * PageSize);
            var answer = await Requests.Get(client, path);
            var pageTotal = Json.Long(answer, shape.Total)
                ?? throw new ToolingException($"Reading GET {path}: Fineract's answer has no {shape.Total}.");
            if (total is { } known && known != pageTotal)
            {
                throw WrittenWhileRead(path, $"its total was {known} and is now {pageTotal}");
            }

            total = pageTotal;
            var items = Json.Property(answer, shape.Entries) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray().ToList() : [];
            foreach (var item in items)
            {
                if (Json.Long(item, "id") is { } id && !ids.Add(id))
                {
                    throw WrittenWhileRead(path, $"it brought the entry with Fineract's id {id} a second time");
                }

                entries.Add(item);
            }

            if (entries.Count >= pageTotal)
            {
                return entries;
            }

            if (items.Count == 0)
            {
                throw WrittenWhileRead(path, $"it brought no entry, with {entries.Count} of {pageTotal} read");
            }
        }
    }

    private static ToolingException WrittenWhileRead(string path, string what) => new(
        $"Reading GET {path}: {what}. Fineract was written to while it was read, and no report was made. " +
        "The way on is report again, when nothing else writes to Fineract.");

    /// <summary>R8: a customer, by its legal form, its state and its external id.</summary>
    private static ReportedCustomer ReadCustomer(JsonElement entry) => new(
        Json.Text(Json.Property(entry, "legalForm"), "code") is { } form ? Without(form, "legalFormType.") : ControlReport.None,
        Without(Code(entry, "status", $"the customer with Fineract's id {Json.Held(entry, "id")}"), "clientStatusType."),
        Json.Text(entry, "externalId"));

    /// <summary>
    /// R9, R12, R13: an account, by the short name of its product, its currency, its state and its external id, with
    /// its balance, its amount on hold, and its interest not yet posted with the date it is as at.
    /// </summary>
    private static ReportedAccount ReadAccount(JsonElement entry, Dictionary<long, string> products, IReadOnlyList<ReportedTransaction> transactions)
    {
        var named = Named(entry);
        var productId = Json.Long(entry, "savingsProductId");
        if (productId is not { } id || !products.TryGetValue(id, out var product))
        {
            throw new ToolingException($"Fineract lists {named} on the product with Fineract's id {Json.Held(entry, "savingsProductId")}, which GET /savingsproducts does not list.");
        }

        // R7, R12, R13: an amount Fineract leaves out of the summary is zero.
        var summary = Json.Property(entry, "summary");
        return new ReportedAccount(
            Json.Text(entry, "externalId"),
            product,
            Json.Text(Json.Property(entry, "currency"), "code") ?? throw new ToolingException($"Fineract lists {named} with no currency."),
            Without(Code(entry, "status", named), "savingsAccountStatusType."),
            Json.Decimal(summary, "accountBalance") ?? 0m,
            Json.Decimal(entry, "savingsAmountOnHold") ?? 0m,
            Json.Decimal(summary, "interestNotPosted") ?? 0m,
            Json.Date(summary, "lastInterestCalculationDate"),
            transactions)
        {
            SubStatus = Json.Text(Json.Property(entry, "subStatus"), "code") is { } code && Without(code, "SavingsAccountSubStatusEnum.") is var subStatus && subStatus != ControlReport.None
                ? subStatus
                : null,
        };
    }

    /// <summary>An account as a refusal or a failure names it: by its account number, or by Fineract's id when it has none.</summary>
    private static string Named(JsonElement account) =>
        Json.Text(account, "externalId") is { } number ? $"the account {number}" : $"the account with Fineract's id {Json.Held(account, "id")}";

    /// <summary>
    /// R10: a transaction, by its business date (<c>date</c>, not <c>submittedOnDate</c>), its kind, its amount, its
    /// <c>entryType</c> and whether it is reversed.
    /// </summary>
    private static ReportedTransaction ReadTransaction(JsonElement entry, string account)
    {
        var named = $"a transaction of {account} with Fineract's id {Json.Held(entry, "id")}";
        return new ReportedTransaction(
            Json.Date(entry, "date") ?? throw new ToolingException($"Fineract gives {named} no date."),
            Without(Code(entry, "transactionType", named), "savingsAccountTransactionType."),
            Json.Decimal(entry, "amount") ?? throw new ToolingException($"Fineract gives {named} no amount."),
            Json.Text(entry, "entryType") switch
            {
                "CREDIT" => EntryType.Credit,
                "DEBIT" => EntryType.Debit,
                _ => throw new ToolingException($"Fineract gives {named} the entryType {Json.Held(entry, "entryType")}, which is neither CREDIT nor DEBIT."),
            },
            Json.Bool(entry, "reversed") ?? false);
    }

    /// <summary>The <c>code</c> of a field such as <c>status</c>, which an entry must have.</summary>
    private static string Code(JsonElement entry, string field, string named) =>
        Json.Text(Json.Property(entry, field), "code") ?? throw new ToolingException($"Fineract lists {named} with no {field}.");

    /// <summary>A code of Fineract without its beginning, as in <c>active</c> for <c>clientStatusType.active</c>.</summary>
    private static string Without(string code, string beginning) =>
        code.StartsWith(beginning, StringComparison.Ordinal) ? code[beginning.Length..] : code;
}
