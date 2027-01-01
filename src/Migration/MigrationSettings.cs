using Microsoft.Extensions.Configuration;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Migration;

/// <summary>
/// The settings of the verbs of the bank's side (MG5 R3; MG8 R16 and R23): environment variables, with the names and the forms that a host has for the same things. A problem
/// names the variable, and never its value.
/// </summary>
/// <param name="Core">The connection string of the module login of the core.</param>
/// <param name="Configuration">What the compositions of the core read of the settings.</param>
/// <param name="TransitAccounts">The migration transit account of each currency that a setting names. Empty for a verb that reads none.</param>
/// <param name="SettlementAccounts">The settlement account of each currency that a setting names. Empty for a verb that reads none.</param>
internal sealed record MigrationSettings(
    string Core,
    IConfiguration Configuration,
    IReadOnlyDictionary<Currency, GlAccountNumber> TransitAccounts,
    IReadOnlyDictionary<Currency, GlAccountNumber> SettlementAccounts)
{
    public const string CoreVariable = "ConnectionStrings__Core";
    public const string TransitAccountsPrefix = "Migration__TransitAccounts__";
    public const string SettlementAccountsPrefix = "Migration__SettlementAccounts__";

    private const string TimeZoneVariable = "Bank__TimeZone";
    private const string StartTimeVariable = "Core__Eod__StartTime";

    /// <summary>What the migration tool must never hold (ADR 0002 point 10).</summary>
    private static readonly string[] Forbidden = ["ConnectionStrings__Owner", "ConnectionStrings__Admin"];

    private static readonly Dictionary<Currency, GlAccountNumber> None = [];

    /// <summary>The settings that the variables give, or null with every problem that they have. Nothing is connected to.</summary>
    /// <param name="environment">The environment variables, by their names.</param>
    /// <param name="named">The GL accounts that the verb is to be named. A variable that names one of the others is no setting of the verb, and is not looked at.</param>
    /// <param name="problems">What is wrong.</param>
    public static MigrationSettings? Read(IReadOnlyDictionary<string, string?> environment, NamedGlAccounts named, out IReadOnlyList<string> problems)
    {
        var found = new List<string>();
        var core = environment.GetValueOrDefault(CoreVariable);
        if (string.IsNullOrWhiteSpace(core))
        {
            found.Add(CoreProblem);
        }

        found.AddRange(environment.Keys
            .Where(name => Forbidden.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .Select(name => $"{name}: the migration tool holds neither the owner's connection string nor an administrator's."));

        // A variable that is not set is left out: the start time has a default then, and an empty text is none.
        var given = new[] { TimeZoneVariable, StartTimeVariable, CoreVariable }.Where(environment.ContainsKey);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(given.Select(name => KeyValuePair.Create(name.Replace("__", ":", StringComparison.Ordinal), environment[name])))
            .Build();
        found.AddRange(LedgerSettings.Check(configuration));

        var transitAccounts = named == NamedGlAccounts.Transit ? GlAccounts(environment, TransitAccountsPrefix, "migration transit account", "1090-NZD", found) : None;
        var settlementAccounts = named == NamedGlAccounts.Settlement ? GlAccounts(environment, SettlementAccountsPrefix, "settlement account", "1010-NZD", found) : None;
        problems = found;
        return found.Count == 0 ? new MigrationSettings(core!, configuration, transitAccounts, settlementAccounts) : null;
    }

    /// <summary>The GL account of each currency that a variable with a prefix names. One at least is needed.</summary>
    private static Dictionary<Currency, GlAccountNumber> GlAccounts(
        IReadOnlyDictionary<string, string?> environment, string prefix, string what, string example, List<string> found)
    {
        var accounts = new Dictionary<Currency, GlAccountNumber>();
        foreach (var (name, value) in environment.Where(variable => variable.Key.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(variable => variable.Key, StringComparer.Ordinal))
        {
            if (!Currency.TryFromCode(name[prefix.Length..], out var currency))
            {
                found.Add($"{name}: its name does not end with the code of a currency that the bank knows, in capital letters.");
            }
            else if (!GlAccountNumber.TryOf(value, out var number))
            {
                found.Add($"{name}: the {what} of a currency is a GL account number, such as {example}.");
            }
            else
            {
                accounts[currency] = number;
            }
        }

        if (accounts.Count == 0 && !found.Exists(problem => problem.StartsWith(prefix, StringComparison.Ordinal)))
        {
            found.Add($"{prefix}<currency>: no variable names the {what} of any currency.");
        }

        return accounts;
    }

    /// <summary>What is said of the connection string whatever is wrong with it: more could repeat a part of it.</summary>
    public static string CoreProblem { get; } =
        $"{CoreVariable}: it has to be the connection string of the module login of the core, mybank_core, with its password, to the bank's own database.";
}

/// <summary>The GL accounts that a verb of the bank's side is named by its settings.</summary>
internal enum NamedGlAccounts
{
    /// <summary>None: the verb writes nothing to the core.</summary>
    None,

    /// <summary>The migration transit accounts, which the opening postings of a load stand against.</summary>
    Transit,

    /// <summary>The settlement accounts, which are the other side of every deposit and withdrawal of a parallel run.</summary>
    Settlement,
}
