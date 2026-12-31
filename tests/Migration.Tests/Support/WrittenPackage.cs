using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// MG5 R36: a package of form 2 that a test writes, by the tables of MG9 and of MG5 R35, with the control file over it. It is the tests' own writer, and shares no
/// code with the legacy side's. The control totals are worked out from the records and from what the cleansing report names, so a package agrees with itself
/// until a test changes it. A test changes a record by its members, the lines of a file, the control totals or the control file, before it is written.
/// </summary>
public sealed class WrittenPackage
{
    /// <summary>The day as at, unless a test names another.</summary>
    public string AsAt { get; init; } = "2026-12-05";

    public static readonly string[] Currencies = ["NZD", "USD"];

    private static readonly string[] DataFiles = ["accounts.jsonl", "customers.jsonl", "gl-balances.jsonl", "products.jsonl"];
    private static readonly string[] RulesWithSums = ["CR2", "CR3", "CR7"];
    private static readonly JsonSerializerOptions Plainly = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public int BatchNumber { get; set; } = 1;

    public Dictionary<string, List<JsonObject>> Records { get; } = DataFiles.ToDictionary(file => file, _ => new List<JsonObject>());

    /// <summary>What each cleansing rule names, by the number of the rule: the line behind its id.</summary>
    public SortedDictionary<int, List<string>> Named { get; } = new(Enumerable.Range(1, 11).ToDictionary(rule => rule, _ => new List<string>()));

    /// <summary>The legacy bank's GL accounts, as the control report gave them.</summary>
    public List<(string Number, string Side, string Amount)> Gl { get; } = [];

    /// <summary>What a test does to the lines of a file before the control file is made over it, by the name of the file.</summary>
    public Dictionary<string, Action<List<string>>> Lines { get; } = [];

    /// <summary>What a test does to the control totals before they are written.</summary>
    public Action<JsonObject> Totals { get; set; } = _ => { };

    /// <summary>What a test does to the control file before it is written.</summary>
    public Action<JsonObject> Control { get; set; } = _ => { };

    public JsonObject Customer(string number) => Records["customers.jsonl"].Single(record => (string?)record["customerNumber"] == number);

    public JsonObject Account(string number) => Records["accounts.jsonl"].Single(record => (string?)record["accountNumber"] == number);

    public JsonObject GlBalance(string number) => Records["gl-balances.jsonl"].Single(record => (string?)record["glAccountNumber"] == number);

    public JsonObject Product(string code) => Records["products.jsonl"].Single(record => (string?)record["productCode"] == code);

    public JsonObject AddCustomer(string number, string kind, string name, string? taxNumber = null, string? chosenRate = null, bool exempt = false) => Add("customers.jsonl", new JsonObject
    {
        ["customerNumber"] = number,
        ["kind"] = kind,
        ["name"] = name,
        ["taxData"] = taxNumber is null ? null : new JsonObject { ["taxNumber"] = taxNumber, ["chosenRate"] = chosenRate, ["exempt"] = exempt },
    });

    public JsonObject AddAccount(
        string number, string customer, string product, string balance, string interest = "0", string? blocks = null, string unusedSince = "2026-12-01", params (string Amount, string Reason)[] holds) =>
        Add("accounts.jsonl", new JsonObject
        {
            ["accountNumber"] = number,
            ["customerNumber"] = customer,
            ["productCode"] = product,
            ["currency"] = Product(product)["currency"]!.DeepClone(),
            ["firstOpenedOn"] = "2026-11-01",
            ["unusedSince"] = unusedSince,
            ["balance"] = balance,
            ["openingAccruedInterest"] = interest,
            ["freeze"] = blocks is null ? null : new JsonObject { ["blocks"] = blocks, ["statedReason"] = $"Taken on: block of {number}" },
            ["holds"] = new JsonArray([.. holds.Select(hold => new JsonObject { ["amount"] = hold.Amount, ["statedReason"] = hold.Reason })]),
        });

    public JsonObject AddGlBalance(string number, string type, string currency, string balance) => Add("gl-balances.jsonl", new JsonObject
    {
        ["glAccountNumber"] = number,
        ["type"] = type,
        ["currency"] = currency,
        ["balance"] = balance,
    });

    public JsonObject AddProduct(string code, string currency, string? rate) => Add("products.jsonl", new JsonObject
    {
        ["productCode"] = code,
        ["currency"] = currency,
        ["rate"] = rate,
    });

    private JsonObject Add(string file, JsonObject record)
    {
        Records[file].Add(record);
        return record;
    }

    /// <summary>Writes the six files into a folder that it makes, and gives the folder.</summary>
    public string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var files = new JsonArray();
        var texts = DataFiles.ToDictionary(file => file, file => Records[file].Select(record => record.ToJsonString(Plainly)).Order(StringComparer.Ordinal).ToList());
        texts["cleansing.txt"] = CleansingLines();
        foreach (var (name, lines) in texts.OrderBy(text => text.Key, StringComparer.Ordinal))
        {
            Lines.GetValueOrDefault(name)?.Invoke(lines);
            var bytes = new UTF8Encoding(false).GetBytes(string.Concat(lines.Select(line => line + "\n")));
            File.WriteAllBytes(Path.Combine(folder, name), bytes);
            files.Add(new JsonObject { ["name"] = name, ["bytes"] = bytes.Length, ["sha256"] = Sha256(bytes) });
        }

        var totals = TotalsOfTheRecords();
        Totals(totals);
        var control = new JsonObject
        {
            ["form"] = 2,
            ["batchNumber"] = BatchNumber,
            ["asAt"] = AsAt,
            ["extract"] = new string('e', 64),
            ["controlReport"] = new string('c', 64),
            ["files"] = files,
            ["controlTotals"] = totals,
        };
        Control(control);
        File.WriteAllText(Path.Combine(folder, "control.json"), control.ToJsonString(Plainly) + "\n");
        return folder;
    }

    /// <summary>The name of the package that lies in a folder: the SHA-256 of its control file.</summary>
    public static string NameOf(string folder) => Sha256(File.ReadAllBytes(Path.Combine(folder, "control.json")));

    /// <summary>The SHA-256 of numbers, as the control report gives it: each followed by a line feed, in ordinal order (LG5 R18).</summary>
    public static string Sha256OfNumbers(IEnumerable<string> numbers) =>
        Sha256(Encoding.UTF8.GetBytes(string.Concat(numbers.Distinct().Order(StringComparer.Ordinal).Select(number => number + "\n"))));

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private List<string> CleansingLines()
    {
        var lines = new List<string> { "cleansing-report 2" };
        foreach (var (rule, named) in Named)
        {
            lines.Add($"rule CR{rule} {named.Count}");
            lines.AddRange(named.Order(StringComparer.Ordinal).Select(line => $"named CR{rule} {line}"));
            if (RulesWithSums.Contains($"CR{rule}"))
            {
                lines.AddRange(Currencies.Select(currency => $"sum CR{rule} {currency} {Plain(SumOf(rule, currency))}"));
            }
        }

        return lines;
    }

    /// <summary>What a rule moved in a currency, from the lines that it names: the figure of interest, the balance, or the difference of the two balances.</summary>
    private decimal SumOf(int rule, string currency) =>
        Named[rule].Select(line => line.Split(' ')).Where(fields => fields.Contains(currency)).Sum(fields => Read(fields[rule == 2 ? 2 : rule == 3 ? 3 : 4]));

    private JsonObject TotalsOfTheRecords()
    {
        var (customers, accounts) = (Records["customers.jsonl"], Records["accounts.jsonl"]);
        var leftOut = Named.Where(rule => rule.Key <= 4).SelectMany(rule => rule.Value.Select(line => line.Split(' ')).Select(fields => (Number: fields[0], Currency: Array.Find(fields, Currencies.Contains)!))).Distinct().ToList();
        var legacyProducts = Named[5].Select(line => line.Split(' ')).ToDictionary(fields => fields[0], fields => fields[3]);
        var credits = Named[6].ToHashSet();
        return new JsonObject
        {
            ["customers"] = Numbers([.. customers.Select(record => (string)record["customerNumber"]!), .. Named[8].Select(line => line.Split(' ')[0])]),
            ["taxNumbersHeld"] = customers.Count(record => record["taxData"] is not null)
                + Named[8].Count(line => line.EndsWith(" held", StringComparison.Ordinal))
                + Named[10].Count(line => !line.EndsWith(" none", StringComparison.Ordinal)),
            ["accounts"] = Numbers([.. accounts.Select(record => (string)record["accountNumber"]!), .. leftOut.Select(account => account.Number)]),
            ["accountsInUse"] = new JsonArray([.. accounts
                .GroupBy(record => (Product: legacyProducts.GetValueOrDefault((string)record["accountNumber"]!) ?? (string)record["productCode"]!, Currency: (string)record["currency"]!))
                .OrderBy(group => group.Key.Product, StringComparer.Ordinal)
                .Select(group => new JsonObject { ["productCode"] = group.Key.Product, ["currency"] = group.Key.Currency, ["count"] = group.Count() })]),
            ["blocks"] = new JsonArray([.. accounts
                .Where(record => record["freeze"] is not null)
                .GroupBy(record => credits.Contains((string)record["accountNumber"]!) ? "credits" : (string)record["freeze"]!["blocks"]!)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new JsonObject { ["blocks"] = group.Key, ["count"] = group.Count() })]),
            ["balances"] = ForEachCurrency(currency => new JsonObject
            {
                ["currency"] = currency,
                ["accounts"] = Of(accounts, currency).Count() + leftOut.Count(account => account.Currency == currency),
                ["amount"] = Written(Of(accounts, currency).Sum(record => Read(record["balance"])) - SumOf(7, currency) + SumOf(3, currency)),
            }),
            ["onHold"] = ForEachCurrency(currency => new JsonObject
            {
                ["currency"] = currency,
                ["accounts"] = Of(accounts, currency).Count(record => record["holds"]!.AsArray().Count > 0),
                ["amount"] = Written(Of(accounts, currency).SelectMany(record => record["holds"]!.AsArray()).Sum(hold => Read(hold!["amount"]))),
            }),
            ["interestNotPosted"] = ForEachCurrency(currency => new JsonObject
            {
                ["currency"] = currency,
                ["amount"] = Written(Of(accounts, currency).Sum(record => Read(record["openingAccruedInterest"])) + SumOf(2, currency)),
            }),
            ["glBalances"] = new JsonArray([.. Gl
                .OrderBy(gl => gl.Number, StringComparer.Ordinal)
                .Select(gl => new JsonObject { ["glAccountNumber"] = gl.Number, ["side"] = gl.Side, ["amount"] = gl.Amount })]),
            ["trialBalance"] = ForEachCurrency(currency => new JsonObject { ["currency"] = currency, ["debits"] = OnSide(currency, "debit"), ["credits"] = OnSide(currency, "credit") }),
        };
    }

    private string OnSide(string currency, string side) =>
        Written(Gl.Where(gl => gl.Side == side && gl.Number.EndsWith(currency, StringComparison.Ordinal)).Sum(gl => Read(gl.Amount)));

    private static JsonObject Numbers(IReadOnlyCollection<string> numbers) => new() { ["count"] = numbers.Distinct().Count(), ["sha256"] = Sha256OfNumbers(numbers) };

    private static JsonArray ForEachCurrency(Func<string, JsonObject> of) => new([.. Currencies.Select(of)]);

    private static IEnumerable<JsonObject> Of(IEnumerable<JsonObject> records, string currency) => records.Where(record => (string?)record["currency"] == currency);

    private static decimal Read(JsonNode? amount) => Read((string)amount!);

    private static decimal Read(string amount) => decimal.Parse(amount, CultureInfo.InvariantCulture);

    /// <summary>An amount as a control report writes one: with the places that it has, and two at least.</summary>
    private static string Written(decimal amount) => amount.ToString("0.00######", CultureInfo.InvariantCulture);

    /// <summary>An amount in a package: with no zero at its end.</summary>
    private static string Plain(decimal amount) => amount.ToString("0.############", CultureInfo.InvariantCulture);
}
