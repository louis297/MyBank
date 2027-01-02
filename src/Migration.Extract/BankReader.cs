namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R9 to R11, R14, R16 and R20 to R22: one reading of the whole legacy bank, one request at a time, in the order of R16.
/// It gathers everything that refuses an extract, and stops at a request that is not answered and at reads that do not agree.
/// Fineract's ids live in this run: they send the next request, and find the customer and the product of an account.
/// </summary>
internal sealed class BankReader
{
    /// <summary>The most entries that a page is asked for (LG5 R6).</summary>
    public const int PageSize = 200;

    private const string Active = LegacyCodes.Active;

    /// <summary>R11: the number of journal entries, and the one that was made last, which has the highest id.</summary>
    private const string EveryEntry = "/journalentries?limit=1&orderBy=id&sortOrder=DESC";
    private const string OneEntry = "dateFormat=yyyy-MM-dd&locale=en&limit=1";

    private readonly FineractClient _client;
    private readonly DateOnly _asAt;
    private readonly Findings _findings = new();
    private readonly Dictionary<string, IReadOnlyList<string>> _records = [];

    private BankReader(FineractClient client, DateOnly asAt) => (_client, _asAt) = (client, asAt);

    public static async Task<WhatWasFound> Read(FineractClient client)
    {
        var (open, closed) = await ReadDates(client);
        if (closed is not { } asAt)
        {
            return new WhatWasFound.Refused(["Fineract has closed no business date: it gives no COB_DATE. An extract is as at the business date that was closed last."]);
        }

        if (open != asAt.AddDays(1))
        {
            return new WhatWasFound.Refused(
            [
                $"Fineract's business date is {(open is { } held ? Member.Written(held) : "not set")}, and the date it closed last is {Member.Written(asAt)}: the one is not the day after the other.",
                "The legacy bank closes one date after the other. Something else has moved this one.",
            ]);
        }

        return await new BankReader(client, asAt).ReadAll();
    }

    private async Task<WhatWasFound> ReadAll()
    {
        var journal = await _client.Get(EveryEntry);
        LookAtTheLastEntry(journal);
        await LookForAnEntryAfter();
        var glAccounts = (await _client.Get("/glaccounts")).Entries();
        var taxGroups = (await _client.Get("/taxes/group")).Entries();
        Keep(DataFile.Taxes, taxGroups.SelectMany(group => group["taxAssociations"].Entries().Select(association => Records.Tax(group, association))));
        var products = await ReadProducts();
        var customers = await ReadCustomers();
        await ReadAccounts(customers, products);
        await ReadGlAccounts(glAccounts);

        // R11: the first two reads again. What came between them was read of one bank only when they agree.
        var (open, closed) = await ReadDates(_client);
        if (closed != _asAt || open != _asAt.AddDays(1))
        {
            throw ReadStopped.WrittenWhileRead($"its business date was {Member.Written(_asAt.AddDays(1))} and is now {(open is { } now ? Member.Written(now) : "not set")}");
        }

        var entries = CountOf(journal);
        if (CountOf(await _client.Get(EveryEntry)) is var again && again != entries)
        {
            throw ReadStopped.WrittenWhileRead($"it held {entries} journal entries and now holds {again}");
        }

        var found = _findings.Lines(_asAt);
        return found.Count > 0 ? new WhatWasFound.Refused(found) : new WhatWasFound.Bank(new BankAsRead(_asAt, _records));
    }

    private void Keep(string file, IEnumerable<JsonLine> records) => _records.Add(file, [.. records.Select(record => record.ToString())]);

    /// <summary>R9: the business date that is open and the one that was closed last, each null when Fineract gives none.</summary>
    private static async Task<(DateOnly? Open, DateOnly? Closed)> ReadDates(FineractClient client)
    {
        var dates = (await client.Get("/businessdate")).Entries();
        DateOnly? Of(string type) => dates.Where(entry => entry["type"].TextOrNull() == type).Select(entry => (DateOnly?)entry["date"].Day()).FirstOrDefault();
        return (Of("BUSINESS_DATE"), Of("COB_DATE"));
    }

    private static long CountOf(Member journal) => journal["totalFilteredRecords"].Whole();

    // ---- R10: a quiet Fineract ----

    /// <summary>
    /// An undo marks a transaction in place, and nothing of the transaction or its account says when (LG6 R33). It adds journal entries, which are dated as the
    /// transaction is and say on which business date they were made (LG6 R34). Ids only rise, so when any entry was made after the date, the last one was.
    /// </summary>
    private void LookAtTheLastEntry(Member journal)
    {
        if (journal["pageItems"].Entries() is [var entry, ..] && entry["submittedOnDate"].Day() is var made && made > _asAt && entry["transactionDate"].Day() is var date && date <= _asAt)
        {
            _findings.NotQuiet($"a journal entry dated {Member.Written(date)} that was made on {Member.Written(made)}");
        }
    }

    private async Task LookForAnEntryAfter()
    {
        var page = await _client.Get($"/journalentries?fromDate={Member.Written(_asAt.AddDays(1))}&{OneEntry}");
        if (page["totalFilteredRecords"].Whole() > 0)
        {
            _findings.NotQuiet(page["pageItems"].Entries() is [var entry, ..]
                ? $"a journal entry dated {entry["transactionDate"].Date()}"
                : "a journal entry");
        }
    }

    private void LookAtTimeline(Member entry, string named)
    {
        foreach (var (name, member) in entry["timeline"].Members())
        {
            if (member.TryDay(out var day) && day > _asAt)
            {
                _findings.NotQuiet($"{named}: {name} {Member.Written(day)}");
            }
        }
    }

    private void LookAtTransaction(Member transaction, string named)
    {
        var (date, booked) = (transaction["date"].Day(), transaction["submittedOnDate"].Day());
        if (date > _asAt)
        {
            _findings.NotQuiet($"{named}: a transaction dated {Member.Written(date)}");
        }
        else if (booked > _asAt)
        {
            _findings.NotQuiet($"{named}: a transaction dated {Member.Written(date)} that was booked on {Member.Written(booked)}");
        }
    }

    // ---- R22: how a thing is named ----

    /// <summary>A thing as a line of standard error names it: by its key, or by Fineract's id when it has none.</summary>
    private static string Named(string what, Member entry, string key) =>
        entry[key].TextOrNull() is { Length: > 0 } text ? $"the {what} {text}" : $"the {what} with Fineract's id {entry["id"].Whole()}";

    private void LookAtKeys(string what, IReadOnlyList<Member> entries, string key)
    {
        foreach (var group in entries.GroupBy(entry => entry[key].TextOrNull() ?? string.Empty, StringComparer.Ordinal))
        {
            var ids = string.Join(", ", group.Select(entry => entry["id"].Whole()));
            if (group.Key.Length == 0)
            {
                _findings.Key($"{what} with no {key}, by Fineract's id: {ids}");
            }
            else if (group.Count() > 1)
            {
                _findings.Key($"{what} with the one {key} {group.Key}, by Fineract's id: {ids}");
            }
        }
    }

    // ---- R16: what is read ----

    /// <summary>R21: the products, and the short name of each by Fineract's id.</summary>
    private async Task<Dictionary<long, string?>> ReadProducts()
    {
        var products = (await _client.Get("/savingsproducts")).Entries();
        LookAtKeys("products", products, "shortName");
        var records = new List<JsonLine>();
        foreach (var product in products)
        {
            records.Add(Records.Product(product, await _client.Get($"/savingsproducts/{product["id"].Whole()}")));
        }

        Keep(DataFile.Products, records);
        return products.ToDictionary(product => product["id"].Whole(), product => product["shortName"].TextOrNull());
    }

    /// <summary>R17: the customers and their identifiers, and the customer number of each by Fineract's id.</summary>
    private async Task<Dictionary<long, string?>> ReadCustomers()
    {
        var customers = await ReadPages(offset => $"/clients?offset={offset}&limit={PageSize}&orderBy=id&sortOrder=ASC", Lists);
        LookAtKeys("customers", customers, "externalId");
        foreach (var customer in customers)
        {
            LookAtTimeline(customer, Named("customer", customer, "externalId"));
        }

        Keep(DataFile.Customers, customers.Select(Records.Customer));
        var identifiers = new List<JsonLine>();
        foreach (var customer in customers)
        {
            var held = await _client.Get($"/clients/{customer["id"].Whole()}/identifiers");
            identifiers.AddRange(held.Entries().Select(identifier => Records.Identifier(customer["externalId"].TextOrNull(), identifier)));
        }

        Keep(DataFile.Identifiers, identifiers);
        return customers.ToDictionary(customer => customer["id"].Whole(), customer => customer["externalId"].TextOrNull());
    }

    /// <summary>R18 and R19: the accounts, and every transaction of each.</summary>
    private async Task ReadAccounts(Dictionary<long, string?> customers, Dictionary<long, string?> products)
    {
        var accounts = await ReadPages(offset => $"/savingsaccounts?offset={offset}&limit={PageSize}&orderBy=id&sortOrder=ASC", Lists);
        LookAtKeys("accounts", accounts, "externalId");
        var records = new List<JsonLine>();
        foreach (var account in accounts)
        {
            var named = Named("account", account, "externalId");
            if (!customers.TryGetValue(account["clientId"].Whole(), out var customer))
            {
                throw ReadStopped.WrittenWhileRead($"{named} is of a customer that the list of customers did not give");
            }

            if (!products.TryGetValue(account["savingsProductId"].Whole(), out var product))
            {
                throw ReadStopped.WrittenWhileRead($"{named} is on a product that the list of products did not give");
            }

            LookAtTimeline(account, named);
            LookAtInterest(account, named);
            records.Add(Records.Account(account, customer, product));
        }

        Keep(DataFile.Accounts, records);
        var transactions = new List<JsonLine>();
        foreach (var account in accounts)
        {
            var number = account["externalId"].TextOrNull();
            var id = account["id"].Whole();
            var searched = await ReadPages(page => $"/savingsaccounts/{id}/transactions/search?offset={page}&limit={PageSize}&orderBy=id&sortOrder=ASC", Searches);
            foreach (var transaction in searched)
            {
                LookAtTransaction(transaction, Named("account", account, "externalId"));
                transactions.Add(Records.Transaction(number, transaction));
            }
        }

        Keep(DataFile.Transactions, transactions);
    }

    /// <summary>
    /// R14: an active account shows interest as at the date, or no date and a figure of zero, as one does that never held
    /// money and one on a product with the rate zero (LG6 R84). An account in any other state is taken as it is.
    /// </summary>
    private void LookAtInterest(Member account, string named)
    {
        if (account["status"]["code"].Text() != Active)
        {
            return;
        }

        var summary = account["summary"];
        var day = summary["lastInterestCalculationDate"].DayOrNull();
        if (day is { } shown ? shown != _asAt : summary["interestNotPosted"].AmountOrNull() is not { IsZero: true })
        {
            _findings.InterestOf($"{named}: {(day is { } other ? $"as at {Member.Written(other)}" : "with no date")}");
        }
    }

    /// <summary>
    /// R20: the GL accounts, each with the running balance of its latest journal entry: the one that is latest by date, and
    /// among those of that date the one with the highest id (LG6 R81).
    /// </summary>
    private async Task ReadGlAccounts(IReadOnlyList<Member> accounts)
    {
        LookAtKeys("GL accounts", accounts, "glCode");
        var records = new List<JsonLine>();
        foreach (var account in accounts)
        {
            var latest = await ReadLatestEntry(account["id"].Whole());
            if (!latest.IsNothing && !latest["runningBalanceComputed"].Flag())
            {
                _findings.NotComputed(Named("GL account", account, "glCode"));
            }

            records.Add(Records.GlAccount(account, latest));
        }

        Keep(DataFile.GlAccounts, records);
    }

    private async Task<Member> ReadLatestEntry(long glAccount)
    {
        var byDate = await _client.Get($"/journalentries?glAccountId={glAccount}&toDate={Member.Written(_asAt)}&{OneEntry}&orderBy=entry_date&sortOrder=DESC");
        if (byDate["pageItems"].Entries() is not [var latest, ..])
        {
            return Member.Nothing;
        }

        var date = Member.Written(latest["transactionDate"].Day());
        var byId = await _client.Get($"/journalentries?glAccountId={glAccount}&fromDate={date}&toDate={date}&{OneEntry}&orderBy=id&sortOrder=DESC&runningBalance=true");
        return byId["pageItems"].Entries() is [var entry, ..]
            ? entry
            : throw ReadStopped.WrittenWhileRead($"a journal entry dated {date} was there and then was not");
    }

    // ---- Pages (LG5 R6; R11) ----

    /// <summary>Where a page holds its entries and its total, and whether <c>offset</c> counts pages or entries.</summary>
    private sealed record PageShape(string Entries, string Total, bool OffsetCountsPages);

    private static readonly PageShape Lists = new("pageItems", "totalFilteredRecords", OffsetCountsPages: false);

    private static readonly PageShape Searches = new("content", "total", OffsetCountsPages: true);

    /// <summary>
    /// Reads page after page until there are as many entries as the total says. A total that changes, an entry that comes
    /// twice and a page with none before the total is reached each show a write between two pages.
    /// </summary>
    private async Task<IReadOnlyList<Member>> ReadPages(Func<int, string> pathAt, PageShape shape)
    {
        var entries = new List<Member>();
        var ids = new HashSet<long>();
        long? total = null;
        for (var page = 0; ; page++)
        {
            var path = pathAt(shape.OffsetCountsPages ? page : page * PageSize);
            var answer = await _client.Get(path);
            var held = answer[shape.Total].Whole();
            if (total is { } before && before != held)
            {
                throw ReadStopped.WrittenWhileRead($"the total of GET {path} was {before} and is now {held}");
            }

            total = held;
            var items = answer[shape.Entries].Entries();
            foreach (var id in items.Select(item => item["id"].Whole()))
            {
                if (!ids.Add(id))
                {
                    throw ReadStopped.WrittenWhileRead($"GET {path} brought the entry with Fineract's id {id} a second time");
                }
            }

            entries.AddRange(items);
            if (entries.Count >= held)
            {
                return entries;
            }

            if (items.Count == 0)
            {
                throw ReadStopped.WrittenWhileRead($"GET {path} brought no entry, with {entries.Count} of {held} read");
            }
        }
    }
}
