namespace MyBank.Migration.Packages;

/// <summary>MG9 R9: the names of the six files of a package. The writer on the legacy side has its own: the two share no code (MG5 R5).</summary>
internal static class PackageFile
{
    public const string Accounts = "accounts.jsonl";
    public const string Cleansing = "cleansing.txt";
    public const string Control = "control.json";
    public const string Customers = "customers.jsonl";
    public const string GlBalances = "gl-balances.jsonl";
    public const string Products = "products.jsonl";

    /// <summary>The five that the control file names, in the ordinal order in which it names them (MG9 R17).</summary>
    public static IReadOnlyList<string> Named { get; } = [Accounts, Cleansing, Customers, GlBalances, Products];
}
