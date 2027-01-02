using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>
/// MG2 R39: an extract that a test writes, records as lines and the manifest over them, in the form of MG4 R24 and R25. A test
/// changes a record by its members, or a whole line of a file, or the manifest, before it is written.
/// </summary>
public sealed class WrittenExtract
{
    public const string First = "C000004";
    public const string Second = "C000005";
    public const string Entity = "C000006";

    /// <summary>On SNZD, of the first customer, with interest, tax and a hold in place. Its transactions give 801.69.</summary>
    public const string Used = "99-0001-0000037-000";

    /// <summary>On SUSD, of the first customer: 500.</summary>
    public const string Dollars = "99-0001-0000037-001";

    /// <summary>On SNZD, of the second customer: 250.</summary>
    public const string Plain = "99-0001-0000045-000";

    /// <summary>On SNZD, of the entity, with no tax withheld: 1000.</summary>
    public const string Corporate = "99-0001-0000053-000";

    private const string Statuses = "savingsAccountStatusType.";
    private const string Types = "savingsAccountTransactionType.";

    private static readonly string[] Files =
        ["accounts.jsonl", "customers.jsonl", "gl-accounts.jsonl", "identifiers.jsonl", "products.jsonl", "taxes.jsonl", "transactions.jsonl"];

    private static readonly JsonSerializerOptions Plainly = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public DateOnly AsAt { get; set; } = new(2026, 12, 5);

    public Dictionary<string, List<JsonObject>> Records { get; } = Files.ToDictionary(file => file, _ => new List<JsonObject>());

    /// <summary>What a test does to the text of a data file before the manifest is made over it.</summary>
    public Dictionary<string, Func<string, string>> Text { get; } = [];

    /// <summary>What a test does to the manifest before it is written.</summary>
    public Action<JsonObject> Manifest { get; set; } = _ => { };

    public JsonObject Customer(string number) => Records["customers.jsonl"].Single(record => (string?)record["externalId"] == number);

    public JsonObject Account(string number) => Records["accounts.jsonl"].Single(record => (string?)record["externalId"] == number);

    public JsonObject GlAccount(string code) => Records["gl-accounts.jsonl"].Single(record => (string?)record["glCode"] == code);

    public JsonObject Product(string shortName) => Records["products.jsonl"].Single(record => (string?)record["shortName"] == shortName);

    public JsonObject TaxNumberOf(string customer) => Records["identifiers.jsonl"].First(record => (string?)record["client"] == customer);

    /// <summary>
    /// "The small extract" of the MG2 spec, in which there is nothing to find: the two savings products with their tax groups
    /// and their GL accounts; two persons and an entity, each with a tax number that is read; and four active accounts, whose
    /// balances are what their transactions give and add up to their GL accounts, one with a hold in place.
    /// </summary>
    public static WrittenExtract Small()
    {
        var small = new WrittenExtract();
        foreach (var (currency, rate, balances) in new[] { ("NZD", "3.650000", ("2049.500000", "2051.690000", "0.470000", "2.660000")), ("USD", "1.825000", ("500.000000", "500.000000", "0", "0")) })
        {
            small.AddGlAccount($"1010-{currency}", $"Settlement ({currency})", "asset", balances.Item1);
            small.AddGlAccount($"2010-{currency}", $"Customer deposits ({currency})", "liability", balances.Item2);
            small.AddGlAccount($"2030-{currency}", $"Withholding tax payable ({currency})", "liability", balances.Item3);
            small.AddGlAccount($"5010-{currency}", $"Interest expense ({currency})", "expense", balances.Item4);
            small.AddTax(currency);
            small.AddProduct($"S{currency}", currency, rate);
        }

        small.AddPerson(First, "David", "White", "49091850");
        small.AddPerson(Second, "Mary", "Brown", "35901981");
        small.AddEntity(Entity, "Demo Corporate 1 Limited", "49098576");

        small.AddAccount(Used, First, "SNZD", "801.690000", "2026-11-10");
        small.AddTransaction(Used, "deposit", "1000.000000", "2026-11-02");
        small.AddTransaction(Used, "withdrawal", "200.500000", "2026-11-10");
        small.AddTransaction(Used, "interestPosting", "2.660000", "2026-12-01");
        small.AddTransaction(Used, "withholdTax", "0.470000", "2026-12-01");
        small.AddTransaction(Used, "onHold", "25.000000", "2026-12-03")["released"] = false;
        small.Account(Used)["savingsAmountOnHold"] = "25.000000";
        small.AddAccount(Dollars, First, "SUSD", "500.000000", "2026-11-03");
        small.AddTransaction(Dollars, "deposit", "500.000000", "2026-11-03");
        small.AddAccount(Plain, Second, "SNZD", "250.000000", "2026-11-04");
        small.AddTransaction(Plain, "deposit", "250.000000", "2026-11-04");
        small.AddAccount(Corporate, Entity, "SNZD", "1000.000000", "2026-11-05");
        small.WithholdsNothing(Corporate);
        small.AddTransaction(Corporate, "deposit", "1000.000000", "2026-11-05");
        return small;
    }

    /// <summary>Takes every customer, identifier, account and transaction out, and leaves the reference data.</summary>
    public WrittenExtract WithNobody()
    {
        foreach (var file in new[] { "customers.jsonl", "identifiers.jsonl", "accounts.jsonl", "transactions.jsonl" })
        {
            Records[file].Clear();
        }

        return this;
    }

    public JsonObject AddPerson(string number, string firstname, string lastname, string? taxNumber = null) =>
        AddCustomer(number, "legalFormType.person", firstname, lastname, null, $"{firstname} {lastname}", taxNumber);

    public JsonObject AddEntity(string number, string fullname, string? taxNumber = null) =>
        AddCustomer(number, "legalFormType.entity", null, null, fullname, fullname, taxNumber);

    private JsonObject AddCustomer(string number, string legalForm, string? firstname, string? lastname, string? fullname, string displayName, string? taxNumber)
    {
        if (taxNumber is not null)
        {
            AddIdentifier(number, taxNumber);
        }

        return Add("customers.jsonl", new JsonObject
        {
            ["externalId"] = number,
            ["status"] = "clientStatusType.active",
            ["legalForm"] = legalForm,
            ["firstname"] = firstname,
            ["lastname"] = lastname,
            ["fullname"] = fullname,
            ["displayName"] = displayName,
            ["activationDate"] = "2026-11-01",
            ["submittedOnDate"] = "2026-11-01",
            ["activatedOnDate"] = "2026-11-01",
            ["closedOnDate"] = null,
        });
    }

    public JsonObject AddIdentifier(string customer, string key, string type = "IRD number") => Add("identifiers.jsonl", new JsonObject
    {
        ["client"] = customer,
        ["documentType"] = type,
        ["documentKey"] = key,
        ["status"] = "clientIdentifierStatusType.active",
    });

    /// <summary>An account, opened on 2026-11-01, which withholds tax when its product does. <paramref name="status"/> and the sub-status are written without their beginnings.</summary>
    public JsonObject AddAccount(string number, string customer, string product = "SNZD", string balance = "0.000000", string? lastUsed = "2026-11-01", string status = "active", string subStatus = "none")
    {
        var held = Product(product);
        return Add("accounts.jsonl", new JsonObject
        {
            ["externalId"] = number,
            ["client"] = customer,
            ["product"] = product,
            ["currency"] = held["currency"]!.DeepClone(),
            ["status"] = Statuses + status,
            ["subStatus"] = "SavingsAccountSubStatusEnum." + subStatus,
            ["submittedOnDate"] = "2026-11-01",
            ["approvedOnDate"] = "2026-11-01",
            ["activatedOnDate"] = "2026-11-01",
            ["closedOnDate"] = status == "closed" ? "2026-11-20" : null,
            ["nominalAnnualInterestRate"] = held["nominalAnnualInterestRate"]!.DeepClone(),
            ["withHoldTax"] = held["withHoldTax"]!.DeepClone(),
            ["allowOverdraft"] = false,
            ["taxGroup"] = held["taxGroup"]?.DeepClone(),
            ["lastActiveTransactionDate"] = lastUsed,
            ["savingsAmountOnHold"] = null,
            ["accountBalance"] = balance,
            ["availableBalance"] = balance,
            ["totalDeposits"] = null,
            ["totalWithdrawals"] = null,
            ["totalInterestEarned"] = null,
            ["totalInterestPosted"] = null,
            ["totalWithholdTax"] = null,
            ["interestNotPosted"] = "0",
            ["lastInterestCalculationDate"] = null,
            ["interestPostedTillDate"] = null,
        });
    }

    /// <summary>Makes an account one from which the legacy bank withholds nothing, as it is for every account of an entity.</summary>
    public void WithholdsNothing(string account) => (Account(account)["withHoldTax"], Account(account)["taxGroup"]) = (false, null);

    /// <summary>
    /// A transaction of a type, written without its beginning, booked on its date unless the test says otherwise. A deposit or a withdrawal is a use of the account, which
    /// then shows its date when that is the latest, as the legacy bank has it.
    /// </summary>
    public JsonObject AddTransaction(string account, string type, string amount, string date = "2026-11-02", string? submittedOn = null)
    {
        if (type is "deposit" or "withdrawal" && Records["accounts.jsonl"].Find(record => (string?)record["externalId"] == account) is { } its
            && string.CompareOrdinal((string?)its["lastActiveTransactionDate"], date) < 0)
        {
            its["lastActiveTransactionDate"] = date;
        }

        return Add("transactions.jsonl", new JsonObject
        {
            ["account"] = account,
            ["date"] = date,
            ["submittedOnDate"] = submittedOn ?? date,
            ["transactionType"] = Types + type,
            ["entryType"] = type is "deposit" or "interestPosting" or "release" ? "CREDIT" : "DEBIT",
            ["amount"] = amount,
            ["runningBalance"] = null,
            ["reversed"] = false,
            ["externalId"] = type is "interestPosting" or "withholdTax" ? null : $"GEN-{Records["transactions.jsonl"].Count + 1:D5}",
            ["released"] = null,
        });
    }

    private JsonObject AddGlAccount(string code, string name, string type, string balance) => Add("gl-accounts.jsonl", new JsonObject
    {
        ["glCode"] = code,
        ["name"] = name,
        ["type"] = $"accountType.{type}",
        ["usage"] = "accountUsage.detail",
        ["disabled"] = false,
        ["manualEntriesAllowed"] = false,
        ["runningBalance"] = balance,
        ["runningBalanceDate"] = "2026-12-05",
    });

    private JsonObject AddProduct(string shortName, string currency, string rate) => Add("products.jsonl", new JsonObject
    {
        ["shortName"] = shortName,
        ["name"] = $"Savings account ({currency})",
        ["currency"] = currency,
        ["decimalPlaces"] = 2,
        ["nominalAnnualInterestRate"] = rate,
        ["interestCompoundingPeriodType"] = "savings.interest.period.savingsCompoundingInterestPeriodType.monthly",
        ["interestPostingPeriodType"] = "savings.interest.posting.period.savingsPostingInterestPeriodType.monthly",
        ["interestCalculationType"] = "savingsInterestCalculationType.dailybalance",
        ["interestCalculationDaysInYearType"] = "savingsInterestCalculationDaysInYearType.days365",
        ["withHoldTax"] = true,
        ["allowOverdraft"] = false,
        ["isDormancyTrackingActive"] = false,
        ["taxGroup"] = $"Withholding tax ({currency})",
        ["accountingRule"] = "accountingRuleType.cash",
        ["accountingMappings"] = new JsonObject
        {
            ["interestOnSavingsAccount"] = $"5010-{currency}",
            ["savingsControlAccount"] = $"2010-{currency}",
            ["savingsReferenceAccount"] = $"1010-{currency}",
        },
    });

    private void AddTax(string currency) => Add("taxes.jsonl", new JsonObject
    {
        ["group"] = $"Withholding tax ({currency})",
        ["component"] = $"Withholding tax 17.5% ({currency})",
        ["percentage"] = "17.500000",
        ["creditAccount"] = $"2030-{currency}",
        ["startDate"] = "2009-01-01",
    });

    private JsonObject Add(string file, JsonObject record)
    {
        Records[file].Add(record);
        return record;
    }

    /// <summary>Writes the seven files and the manifest into a folder that it makes.</summary>
    public string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var files = new JsonArray();
        foreach (var name in Files)
        {
            var text = string.Concat(Records[name].Select(record => record.ToJsonString(Plainly)).Order(StringComparer.Ordinal).Select(line => line + "\n"));
            var bytes = new UTF8Encoding(false).GetBytes(Text.TryGetValue(name, out var change) ? change(text) : text);
            File.WriteAllBytes(Path.Combine(folder, name), bytes);
            files.Add(new JsonObject { ["name"] = name, ["bytes"] = bytes.Length, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes)) });
        }

        var manifest = new JsonObject { ["form"] = 1, ["asAt"] = AsAt.ToString("yyyy-MM-dd"), ["files"] = files };
        Manifest(manifest);
        File.WriteAllText(Path.Combine(folder, "extract.json"), manifest.ToJsonString(Plainly) + "\n");
        return folder;
    }
}
