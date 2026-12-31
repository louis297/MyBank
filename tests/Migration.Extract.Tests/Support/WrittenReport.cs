using System.Globalization;
using System.Text;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>
/// MG9 R26: a control report of form 2 that a test writes, from the figures that it names, by the table of LG5 R18. What the
/// legacy tooling adds up or compares is added up and compared here too, so a test that changes a figure gets a report that
/// agrees with itself. It shares no code with the legacy tooling. A test that wants a report that does not agree changes a line.
/// </summary>
public sealed class WrittenReport
{
    private static readonly string[] Currencies = ["NZD", "USD"];

    private readonly List<Action<List<string>>> _changes = [];

    public string AsAt { get; set; } = "2026-12-05";

    /// <summary>By legal form and state, such as <c>person active</c>.</summary>
    public Dictionary<string, int> Customers { get; } = [];

    public int TaxNumbers { get; set; }

    /// <summary>By short name, currency and state, such as <c>SNZD NZD active</c>.</summary>
    public Dictionary<string, int> Accounts { get; } = [];

    /// <summary>By sub-status, such as <c>blockDebit</c>.</summary>
    public Dictionary<string, int> Blocked { get; } = [];

    /// <summary>The lines that count the history: <c>transactions</c>, <c>reversed</c> and <c>sum</c>, in their order.</summary>
    public List<string> History { get; } = [];

    /// <summary>By currency.</summary>
    public Dictionary<string, decimal> Balances { get; } = new() { ["NZD"] = 0, ["USD"] = 0 };

    public Dictionary<string, (int Accounts, decimal Amount)> OnHold { get; } = new() { ["NZD"] = (0, 0), ["USD"] = (0, 0) };

    /// <summary>By currency and date, such as <c>NZD none</c>.</summary>
    public Dictionary<string, (int Accounts, decimal Amount)> InterestAsAt { get; } = [];

    /// <summary>The sixteen GL accounts, each on the side of its type.</summary>
    public Dictionary<string, decimal> Gl { get; } = Currencies
        .SelectMany(currency => new[] { "1010", "1900", "2010", "2030", "2900", "4900", "5010", "5900" }.Select(code => $"{code}-{currency}"))
        .ToDictionary(code => code, _ => 0m);

    /// <summary>What the transactions give, by currency, where it is not the balances.</summary>
    public Dictionary<string, decimal> Movements { get; } = [];

    /// <summary>The GL accounts whose running balance is another, by currency.</summary>
    public Dictionary<string, string> RunningBalances { get; } = [];

    /// <summary>"The small report" of the MG9 spec: it agrees with the small extract (<see cref="WrittenExtract.Small"/>).</summary>
    public static WrittenReport Small() => new()
    {
        TaxNumbers = 3,
        Customers = { ["entity active"] = 1, ["person active"] = 2 },
        Accounts = { ["SNZD NZD active"] = 3, ["SUSD USD active"] = 1 },
        History =
        {
            "transactions 2026-11-02 deposit 1",
            "transactions 2026-11-03 deposit 1",
            "transactions 2026-11-04 deposit 1",
            "transactions 2026-11-05 deposit 1",
            "transactions 2026-11-10 withdrawal 1",
            "transactions 2026-12-01 interestPosting 1",
            "transactions 2026-12-01 withholdTax 1",
            "transactions 2026-12-03 onHold 1",
            "sum NZD deposit 3 2250.00",
            "sum NZD interestPosting 1 2.66",
            "sum NZD onHold 1 25.00",
            "sum NZD withdrawal 1 200.50",
            "sum NZD withholdTax 1 0.47",
            "sum USD deposit 1 500.00",
        },
        Balances = { ["NZD"] = 2051.69m, ["USD"] = 500m },
        OnHold = { ["NZD"] = (1, 25m) },
        InterestAsAt = { ["NZD none"] = (3, 0), ["USD none"] = (1, 0) },
        Gl =
        {
            ["1010-NZD"] = 2049.5m, ["2010-NZD"] = 2051.69m, ["2030-NZD"] = 0.47m, ["5010-NZD"] = 2.66m,
            ["1010-USD"] = 500m, ["2010-USD"] = 500m,
        },
    };

    /// <summary>Puts another line, or none, in the place of a line of the text.</summary>
    public WrittenReport With(string line, params string[] instead)
    {
        _changes.Add(lines =>
        {
            var at = lines.IndexOf(line);
            Assert.That(at, Is.Not.Negative, $"the report has the line {line}");
            lines.RemoveAt(at);
            lines.InsertRange(at, instead);
        });
        return this;
    }

    /// <summary>Changes the lines of the text in any way.</summary>
    public WrittenReport Change(Action<List<string>> change)
    {
        _changes.Add(change);
        return this;
    }

    /// <summary>The number of a line of the text, counted from 1.</summary>
    public int NumberOf(string line) => Lines().IndexOf(line) + 1;

    public string Text => string.Concat(Lines().Select(line => line + "\n"));

    /// <summary>Writes the report into a file, and gives back the file.</summary>
    public string Write(string file)
    {
        File.WriteAllBytes(file, new UTF8Encoding(false).GetBytes(Text));
        return file;
    }

    public List<string> Lines()
    {
        List<string> lines =
        [
            "control-report 2",
            $"as-at {AsAt}",
            .. Sorted(Customers.Select(customers => $"customers {customers.Key} {customers.Value}")),
            $"customer-numbers {Customers.Values.Sum()} {CustomerNumbers}",
            $"tax-numbers {TaxNumbers}",
            .. Sorted(Accounts.Select(accounts => $"accounts {accounts.Key} {accounts.Value}")),
            .. Sorted(Blocked.Select(blocked => $"blocked {blocked.Key} {blocked.Value}")),
            $"account-numbers {Accounts.Values.Sum()} {AccountNumbers}",
            .. History,
            .. Currencies.Select(currency => $"balances {currency} {AccountsIn(currency)} {Written(Balances[currency])}"),
            .. Currencies.Select(currency => $"on-hold {currency} {OnHold[currency].Accounts} {Written(OnHold[currency].Amount)}"),
            .. Currencies.Select(currency => $"interest-not-posted {currency} {Written(InterestAsAt.Where(date => date.Key.StartsWith(currency, StringComparison.Ordinal)).Sum(date => date.Value.Amount))}"),
            .. Sorted(InterestAsAt.Select(date => $"interest-as-at {date.Key} {date.Value.Accounts} {Written(date.Value.Amount)}")),
            .. Sorted(Gl.Select(account => $"gl {account.Key} {(IsDebit(account.Key) ? "debit" : "credit")} {Written(account.Value)}")),
            .. Currencies.Select(currency => $"trial-balance {currency} {Written(Side(currency, debit: true))} {Written(Side(currency, debit: false))}"),
            .. Currencies.SelectMany(currency => new[]
            {
                Check(currency, "deposits", Balances[currency], Gl[$"2010-{currency}"]),
                Check(currency, "movements", Movements.GetValueOrDefault(currency, Balances[currency]), Balances[currency]),
                $"check {currency} running-balances {(RunningBalances.TryGetValue(currency, out var codes) ? $"differs {codes}" : "agrees")}",
                Check(currency, "trial-balance", Side(currency, debit: true), Side(currency, debit: false)),
            }),
        ];
        foreach (var change in _changes)
        {
            change(lines);
        }

        return lines;
    }

    /// <summary>What stands for the SHA-256 of the numbers: the figures of the default bank's report (LG5 R18).</summary>
    public const string CustomerNumbers = "683f6cca4bec5021e89dfe135772bc40e42d46059612b1657f300b8420332134";

    public const string AccountNumbers = "cd5b84c5331a8f50ce9da2b0ff8d599932d76c78c402781fd527fc0c0cc85eea";

    private int AccountsIn(string currency) => Accounts.Where(accounts => accounts.Key.Split(' ')[1] == currency).Sum(accounts => accounts.Value);

    private decimal Side(string currency, bool debit) =>
        Gl.Where(account => account.Key.EndsWith(currency, StringComparison.Ordinal) && IsDebit(account.Key) == debit).Sum(account => account.Value);

    private static bool IsDebit(string code) => code[0] is '1' or '5';

    private static string Check(string currency, string name, decimal first, decimal second) =>
        $"check {currency} {name} {(first == second ? "agrees" : $"differs {Written(first)} {Written(second)}")}";

    private static IEnumerable<string> Sorted(IEnumerable<string> lines) => lines.Order(StringComparer.Ordinal);

    private static string Written(decimal amount) => amount.ToString("0.00####", CultureInfo.InvariantCulture);
}
