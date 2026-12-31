using Microsoft.Extensions.Configuration;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Migration;

/// <summary>
/// The settings of the two verbs of the bank's side (MG5 R3): environment variables, with the names and the forms that a host has for the same things. A problem
/// names the variable, and never its value.
/// </summary>
/// <param name="Core">The connection string of the module login of the core.</param>
/// <param name="Configuration">What the compositions of the core read of the settings.</param>
/// <param name="TransitAccounts">The migration transit account of each currency that a setting names.</param>
internal sealed record MigrationSettings(string Core, IConfiguration Configuration, IReadOnlyDictionary<Currency, GlAccountNumber> TransitAccounts)
{
    public const string CoreVariable = "ConnectionStrings__Core";
    public const string TransitAccountsPrefix = "Migration__TransitAccounts__";

    private const string TimeZoneVariable = "Bank__TimeZone";
    private const string StartTimeVariable = "Core__Eod__StartTime";

    /// <summary>What the migration tool must never hold (ADR 0002 point 10).</summary>
    private static readonly string[] Forbidden = ["ConnectionStrings__Owner", "ConnectionStrings__Admin"];

    /// <summary>The settings that the variables give, or null with every problem that they have. Nothing is connected to.</summary>
    public static MigrationSettings? Read(IReadOnlyDictionary<string, string?> environment, out IReadOnlyList<string> problems)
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

        var transitAccounts = new Dictionary<Currency, GlAccountNumber>();
        foreach (var (name, value) in environment.Where(variable => variable.Key.StartsWith(TransitAccountsPrefix, StringComparison.Ordinal)).OrderBy(variable => variable.Key, StringComparer.Ordinal))
        {
            if (!Currency.TryFromCode(name[TransitAccountsPrefix.Length..], out var currency))
            {
                found.Add($"{name}: its name does not end with the code of a currency that the bank knows, in capital letters.");
            }
            else if (!GlAccountNumber.TryOf(value, out var number))
            {
                found.Add($"{name}: the migration transit account of a currency is a GL account number, such as 1090-NZD.");
            }
            else
            {
                transitAccounts[currency] = number;
            }
        }

        if (transitAccounts.Count == 0 && !found.Exists(problem => problem.StartsWith(TransitAccountsPrefix, StringComparison.Ordinal)))
        {
            found.Add($"{TransitAccountsPrefix}<currency>: no variable names the migration transit account of any currency.");
        }

        problems = found;
        return found.Count == 0 ? new MigrationSettings(core!, configuration, transitAccounts) : null;
    }

    /// <summary>What is said of the connection string whatever is wrong with it: more could repeat a part of it.</summary>
    public static string CoreProblem { get; } =
        $"{CoreVariable}: it has to be the connection string of the module login of the core, mybank_core, with its password, to the bank's own database.";
}
