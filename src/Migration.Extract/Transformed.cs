namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R5: what the transform gives: everything that is brought, with what each cleansing rule did; or every stop. Exactly one of
/// the two.
/// </summary>
internal abstract class Transformed
{
    private Transformed()
    {
    }

    public sealed class Brought(
        IReadOnlyList<BroughtCustomer> customers,
        IReadOnlyList<BroughtAccount> accounts,
        IReadOnlyList<GlBalance> glBalances,
        IReadOnlyList<NamedProduct> products,
        IReadOnlyList<CleansingRule> rules) : Transformed
    {
        public IReadOnlyList<BroughtCustomer> Customers { get; } = customers;

        public IReadOnlyList<BroughtAccount> Accounts { get; } = accounts;

        public IReadOnlyList<GlBalance> GlBalances { get; } = glBalances;

        /// <summary>One for each product code that an account names, and no other.</summary>
        public IReadOnlyList<NamedProduct> Products { get; } = products;

        /// <summary>The eleven cleansing rules, in their order.</summary>
        public IReadOnlyList<CleansingRule> Rules { get; } = rules;
    }

    /// <summary>One stop or more, in the ordinal order of their lines.</summary>
    public sealed class Stopped(IReadOnlyList<Stop> stops) : Transformed
    {
        public IReadOnlyList<Stop> Stops { get; } = stops;
    }
}

/// <summary>MG9 R12: a customer that is brought. A class and not a record: nothing here writes a name by itself (MG2 R8).</summary>
internal sealed class BroughtCustomer(string number, string kind, string name, TaxData? taxData)
{
    public string Number { get; } = number;

    public string Kind { get; } = kind;

    public string Name { get; } = name;

    public TaxData? TaxData { get; } = taxData;
}

/// <summary>MG2 R23: the tax number of a customer, in digits, and the chosen rate or none. The legacy bank holds no exemption.</summary>
internal sealed class TaxData(string taxNumber, decimal? chosenRate)
{
    public string TaxNumber { get; } = taxNumber;

    public decimal? ChosenRate { get; } = chosenRate;
}

/// <summary>
/// MG9 R13: an account that is taken on, with everything that it brings. Its currency is that of its legacy product, and its holds
/// are in the order of their lines in the extract (R8).
/// </summary>
internal sealed record BroughtAccount(
    string Number, string Customer, string ProductCode, string Currency, DateOnly FirstOpenedOn, DateOnly UnusedSince, decimal Balance, decimal OpeningAccruedInterest,
    AccountFreeze? Freeze, IReadOnlyList<BroughtHold> Holds);

/// <summary>MG2 R27: the account freeze that an account is taken on with: what it blocks, in the bank's words, and why.</summary>
internal sealed record AccountFreeze(string Blocks, string StatedReason);

/// <summary>MG2 R27: a hold that an account is taken on with.</summary>
internal sealed record BroughtHold(decimal Amount, string StatedReason);

/// <summary>
/// MG9 R14: the balance that a GL account of the new core brings by an opening posting of its own: other than zero, and above zero on
/// the side that raises a GL account of its type.
/// </summary>
internal sealed record GlBalance(string GlAccountNumber, string Type, string Currency, decimal Balance);

/// <summary>
/// MG9 R8 and R14: what the accounts of a package ask of a product that they name: its currency, and the rate that it has to pay for
/// them to earn what they earned, or null where the mapping asks none.
/// </summary>
internal sealed record NamedProduct(string ProductCode, string Currency, decimal? Rate);

/// <summary>
/// MG9 R6 and R16: what one cleansing rule did: its id, and for each record that it held for the key with what the rule names beside
/// it, in ordinal order. A rule that moves money has a sum for each of the mapping's currencies, and any other has none. It holds no
/// name of a customer and no tax number.
/// </summary>
internal sealed record CleansingRule(string Id, IReadOnlyList<string> Named, IReadOnlyList<(string Currency, decimal Amount)> Sums);

/// <summary>MG9 R7: one record that no row of the mapping and no cleansing rule covers: a word, its key, and what stands beside the key.</summary>
internal sealed record Stop(string Word, string Key, string Beside)
{
    public string Line => Beside.Length == 0 ? $"stopped {Word} {Key}" : $"stopped {Word} {Key} {Beside}";
}
