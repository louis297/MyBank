using System.Security.Cryptography;
using System.Text;

namespace MyBank.Migration.Extract;

/// <summary>MG4 R24: the names of the seven data files.</summary>
internal static class DataFile
{
    public const string Accounts = "accounts.jsonl";
    public const string Customers = "customers.jsonl";
    public const string GlAccounts = "gl-accounts.jsonl";
    public const string Identifiers = "identifiers.jsonl";
    public const string Products = "products.jsonl";
    public const string Taxes = "taxes.jsonl";
    public const string Transactions = "transactions.jsonl";

    /// <summary>The seven, in the ordinal order of the names.</summary>
    public static IReadOnlyList<string> All { get; } = [Accounts, Customers, GlAccounts, Identifiers, Products, Taxes, Transactions];
}

/// <summary>One file of an extract, as bytes, with the number of its records.</summary>
internal sealed record WrittenFile(string Name, int Records, byte[] Bytes)
{
    public string Sha256 { get; } = Convert.ToHexStringLower(SHA256.HashData(Bytes));
}

/// <summary>
/// MG4 R24 to R26: an extract, the seven data files and the manifest, as bytes.
/// The lines of a data file are in the ordinal order of their text, so the same records give the same bytes, in whatever
/// order Fineract answered.
/// </summary>
internal sealed class ExtractFiles
{
    public const string ManifestName = "extract.json";

    /// <summary>The number of the form: a change to a file, a member or the order changes it.</summary>
    public const int Form = 1;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private ExtractFiles(IReadOnlyList<WrittenFile> data, WrittenFile manifest) => (Data, Manifest) = (data, manifest);

    /// <summary>The seven data files, in the ordinal order of their names.</summary>
    public IReadOnlyList<WrittenFile> Data { get; }

    public WrittenFile Manifest { get; }

    public static ExtractFiles Of(BankAsRead bank)
    {
        var data = DataFile.All.Select(name => new WrittenFile(name, bank.Records[name].Count, Lines(bank.Records[name].Order(StringComparer.Ordinal)))).ToList();
        var manifest = new JsonLine()
            .Whole("form", Form)
            .Text("asAt", Member.Written(bank.AsAt))
            .Array("files", data.Select(file => new JsonLine().Text("name", file.Name).Whole("bytes", file.Bytes.LongLength).Text("sha256", file.Sha256)));
        return new ExtractFiles(data, new WrittenFile(ManifestName, 1, Lines([manifest.ToString()])));
    }

    private static byte[] Lines(IEnumerable<string> lines) => Utf8.GetBytes(string.Concat(lines.Select(line => line + '\n')));
}
