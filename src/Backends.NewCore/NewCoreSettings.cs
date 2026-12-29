using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.NewCore;

/// <summary>
/// What the adapter is told by configuration (MG1 R5): the settlement account of each currency, by its GL account number. Nothing in the chart says which
/// GL account is one. That it exists is not looked at here: a booking finds what is wrong (R24).
/// </summary>
public sealed class NewCoreSettings
{
    private const string SettlementAccountsKey = "NewCore:SettlementAccounts";

    private readonly Dictionary<Currency, GlAccountNumber> _settlementAccounts;

    private NewCoreSettings(Dictionary<Currency, GlAccountNumber> settlementAccounts) => _settlementAccounts = settlementAccounts;

    /// <summary>The settlement accounts, for the host's log. A GL account number is no secret.</summary>
    public string ToLogText() =>
        string.Join(", ", _settlementAccounts.OrderBy(its => its.Key.Code, StringComparer.Ordinal).Select(its => $"{its.Value} for {its.Key}"));

    /// <summary>The settlement account of a currency, or null when the configuration names none for it.</summary>
    internal GlAccountNumber? SettlementAccountOf(Currency currency) => _settlementAccounts.GetValueOrDefault(currency);

    /// <summary>Each problem with the settings, as one line that names the variable.</summary>
    /// <param name="settingsBelow">Gives the settings directly below a key, each by its own last part (R1).</param>
    public static IReadOnlyList<string> Check(Func<string, IEnumerable<KeyValuePair<string, string?>>> settingsBelow)
    {
        ArgumentNullException.ThrowIfNull(settingsBelow);
        var settings = settingsBelow(SettlementAccountsKey).ToList();
        return settings.Count == 0
            ? [$"{Variable(SettlementAccountsKey)}: with the new core as the backend, the settlement account of one currency at least is named, as {Variable(SettlementAccountsKey)}__NZD."]
            : [.. settings.Select(Problem).OfType<string>()];
    }

    /// <summary>The settings, when <see cref="Check"/> found no problem with them.</summary>
    public static NewCoreSettings From(Func<string, IEnumerable<KeyValuePair<string, string?>>> settingsBelow) => Check(settingsBelow) is [var problem, ..]
        ? throw new InvalidOperationException(problem)
        : new NewCoreSettings(settingsBelow(SettlementAccountsKey).ToDictionary(its => Currency.FromCode(its.Key), its => GlAccountNumber.Of(its.Value!)));

    private static string? Problem(KeyValuePair<string, string?> setting) =>
        !Currency.TryFromCode(setting.Key, out _) ? $"{Variable(setting)}: the bank knows no currency of this code. A code is written in capital letters."
        : !GlAccountNumber.TryOf(setting.Value, out _) ? $"{Variable(setting)}: a settlement account is named by its GL account number, 1 to 20 capital letters, digits and hyphens."
        : null;

    private static string Variable(KeyValuePair<string, string?> setting) => Variable($"{SettlementAccountsKey}:{setting.Key}");

    private static string Variable(string key) => key.Replace(":", "__", StringComparison.Ordinal);
}
