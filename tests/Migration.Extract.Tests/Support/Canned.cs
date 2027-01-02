using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>
/// The bodies of Fineract's responses, kept under Canned/ byte for byte (MG4 R30). The name of a file is the request that it
/// answered: its path with <c>_</c> for each <c>/</c>, and then <c>_</c> before each parameter of its query.
/// </summary>
internal static partial class Canned
{
    private const string OneEntry = "dateFormat=yyyy-MM-dd_locale=en_limit=1";
    private const string ById = "orderBy=id_sortOrder=ASC";

    public const string BusinessDate = "businessdate";

    /// <summary>The number of journal entries, and the one that was made last.</summary>
    public const string EveryEntry = "journalentries_limit=1_orderBy=id_sortOrder=DESC";
    public const string NoEntryAfter = "journalentries_fromDate=2026-12-06_" + OneEntry;
    public const string GlAccounts = "glaccounts";
    public const string TaxGroups = "taxes_group";
    public const string Products = "savingsproducts";
    public const string Product = "savingsproducts_1";

    /// <summary>An entity and a person.</summary>
    public const string Customers = "clients_offset=2_limit=2_" + ById;
    public const string Identifiers = "clients_6_identifiers";

    /// <summary>A person who was a customer for a day and is closed. It was recorded from the migration bank, in which a customer was closed for it: no bank of the legacy tooling has one.</summary>
    public const string ClosedCustomer = "clients_offset=388_limit=1_" + ById;

    /// <summary>An account that was closed and never held money, and one that has earned and has an amount on hold.</summary>
    public const string Accounts = "savingsaccounts_offset=14_limit=2_" + ById;
    public const string Transactions = "savingsaccounts_8_transactions_search_offset=0_limit=200_" + ById;

    /// <summary>A hold that was released and one in place, among other transactions.</summary>
    public const string Holds = "savingsaccounts_16_transactions_search_offset=0_limit=200_" + ById;
    public const string LatestByDate = "journalentries_glAccountId=3_toDate=2026-12-05_" + OneEntry + "_orderBy=entry_date_sortOrder=DESC";
    public const string LatestById = "journalentries_glAccountId=3_fromDate=2026-12-05_toDate=2026-12-05_" + OneEntry + "_orderBy=id_sortOrder=DESC_runningBalance=true";
    public const string NoLatest = "journalentries_glAccountId=2_toDate=2026-12-05_" + OneEntry + "_orderBy=entry_date_sortOrder=DESC";

    /// <summary>The answers to the requests of R16, a page of a list cut to a few entries.</summary>
    public static readonly string[] Answers =
    [
        BusinessDate, EveryEntry, NoEntryAfter, GlAccounts, TaxGroups, Products, Product, Customers, ClosedCustomer, Identifiers, Accounts, Transactions, Holds, LatestByDate, LatestById, NoLatest,
    ];

    public const string WrongPassword = "businessdate_wrong-password.401";
    public const string NoSuchProduct = "savingsproducts_99.404";

    public static string Text(string name) => Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Canned", name + ".json")));

    public static JsonElement Element(string name)
    {
        using var document = JsonDocument.Parse(Text(name));
        return document.RootElement.Clone();
    }

    /// <summary>The request that a canned answer was the answer to: its path and its query.</summary>
    public static string Request(string name)
    {
        var parts = Parameter().Split(name);
        return "/" + parts[0].Replace('_', '/') + (parts.Length == 1 ? string.Empty : "?" + string.Join('&', parts[1..]));
    }

    [GeneratedRegex("_(?=[A-Za-z]+=)")]
    private static partial Regex Parameter();
}
