using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R3, R4: the input words, the arguments of a command that name a bank: <c>seed=</c>, <c>first=</c>,
/// <c>customers=</c> and <c>dirty=</c>, each one value of the input, or <c>migration</c>, which stands for the four of
/// the migration bank. A value that no word names is the default bank's, so no word at all names the default bank.
/// <c>rebuild</c> and <c>extend</c> take <c>last=</c> besides, which gives the stretch its last business date.
/// </summary>
public sealed record InputWords(BankInput Input, Stretch Stretch)
{
    private const string Migration = "migration";
    private const string Seed = "seed";
    private const string First = "first";
    private const string Customers = "customers";
    private const string Dirty = "dirty";
    private const string Last = "last";

    /// <summary>What a command says of the words when its arguments are wrong.</summary>
    public const string Usage =
        "Words that name a bank: seed=<n> first=<yyyy-MM-dd> customers=<n> dirty=yes|no, or migration. rebuild takes last=<yyyy-MM-dd> too, and extend needs it. Without a word the bank is the default bank.";

    /// <summary>What a command with no input word is told.</summary>
    public static InputWords None { get; } = new(BankInput.Default, Stretch.Default);

    /// <summary>
    /// Reads the words of <paramref name="verb"/>. A word the verb does not take, a word given twice, a word in another
    /// form, and values that give no input or no stretch are wrong: what is wrong is given back in place of them.
    /// </summary>
    public static (InputWords Words, string? Wrong) Read(string verb, IEnumerable<string> arguments, bool takesLast)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var argument in arguments)
        {
            var sign = argument.IndexOf('=', StringComparison.Ordinal);
            var (name, value) = sign < 0 ? (argument, string.Empty) : (argument[..sign], argument[(sign + 1)..]);
            var known = sign < 0 ? name == Migration : name is Seed or First or Customers or Dirty || (name == Last && takesLast);
            if (!known)
            {
                return Wrong($"The verb {verb} takes no word {argument}.");
            }

            if (!values.TryAdd(name, value))
            {
                return Wrong($"The word {name} is given twice.");
            }
        }

        if (values.ContainsKey(Migration) && values.Keys.FirstOrDefault(name => name is not (Migration or Last)) is { } beside)
        {
            return Wrong($"The word {Migration} names the whole bank, and {beside}= stands beside it.");
        }

        var bank = values.ContainsKey(Migration) ? BankInput.Migration : BankInput.Default;
        long seed = bank.Seed;
        long customers = bank.Customers;
        var (first, dirty) = (bank.FirstBusinessDate, bank.DirtyData);
        DateOnly? last = null;
        foreach (var (name, value) in values.Where(word => word.Key != Migration))
        {
            var read = name switch
            {
                Seed => Number(value, out seed),
                Customers => Number(value, out customers),
                First => Date(value, out first),
                Last => Date(value, out var named) && (last = named) is not null,
                _ => value is "yes" or "no",
            };
            if (!read)
            {
                return Wrong($"{name}={value} is not a word of the form {Form(name)}.");
            }

            dirty = name == Dirty ? value == "yes" : dirty;
        }

        if (customers > BankInput.MostCustomers || BankInput.Create(seed, first, (int)customers, dirty) is not { } input)
        {
            return Wrong(
                $"There is no bank with seed={Text(seed)} first={BusinessDates.Text(first)} customers={Text(customers)} dirty={(dirty ? "yes" : "no")}: a seed is at " +
                $"most {Text(int.MaxValue)}, there are 1 to {Text(BankInput.MostCustomers)} customers, and the first business date is not before {BusinessDates.Text(BankInput.Earliest(dirty))}.");
        }

        return Stretch.Of(input, last) is { } stretch
            ? (new InputWords(input, stretch), null)
            : Wrong($"last={BusinessDates.Text(last!.Value)} is before the first business date, {BusinessDates.Text(first)}, or more than {Text(Stretch.MostDays)} days after it.");
    }

    private static (InputWords, string?) Wrong(string why) => (None, why);

    private static string Form(string name) => name switch
    {
        Seed or Customers => $"{name}=<n>",
        Dirty => "dirty=yes or dirty=no",
        _ => $"{name}={BusinessDates.DateFormat}",
    };

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>Digits and nothing else: no sign, no space and no point.</summary>
    private static bool Number(string text, out long number) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private static bool Date(string text, out DateOnly date)
    {
        date = Command.ReadDate(text) ?? default;
        return date != default;
    }
}
