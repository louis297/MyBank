using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.NewCore;

/// <summary>
/// What the adapter is told by configuration (MG1 R5): the settlement account of each currency, by its GL account number. Nothing in the chart says which
/// GL account is one. That it exists is not looked at here: a booking finds what is wrong (R24).
/// </summary>
public sealed class NewCoreSettings
{
    private NewCoreSettings()
    {
    }

    /// <summary>The settlement accounts, for the host's log. A GL account number is no secret.</summary>
    public string ToLogText() => throw new NotImplementedException();

    /// <summary>The settlement account of a currency, or null when the configuration names none for it.</summary>
    internal GlAccountNumber? SettlementAccountOf(Currency currency) => throw new NotImplementedException();

    /// <summary>Each problem with the settings, as one line that names the variable.</summary>
    /// <param name="settingsBelow">Gives the settings directly below a key, each by its own last part (R1).</param>
    public static IReadOnlyList<string> Check(Func<string, IEnumerable<KeyValuePair<string, string?>>> settingsBelow) => throw new NotImplementedException();

    /// <summary>The settings, when <see cref="Check"/> found no problem with them.</summary>
    public static NewCoreSettings From(Func<string, IEnumerable<KeyValuePair<string, string?>>> settingsBelow) => throw new NotImplementedException();
}
