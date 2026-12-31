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

/// <summary>One file of an extract or of a package, as bytes, with the number of its records.</summary>
internal sealed record WrittenFile(string Name, int Records, byte[] Bytes)
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public string Sha256 { get; } = Convert.ToHexStringLower(SHA256.HashData(Bytes));

    /// <summary>A data file of these records: a line for each, in the ordinal order of their text (MG4 R24; MG9 R10).</summary>
    public static WrittenFile Of(string name, IEnumerable<JsonLine> records) => Of(name, records.Select(record => record.ToString()));

    /// <summary>A data file of these records, as text.</summary>
    public static WrittenFile Of(string name, IEnumerable<string> records) => InThisOrder(name, records.Order(StringComparer.Ordinal));

    /// <summary>A file of these lines as they stand: UTF-8 with no byte order mark, and a line feed at the end of each line.</summary>
    public static WrittenFile InThisOrder(string name, IEnumerable<string> lines)
    {
        var all = lines.Select(line => line + '\n').ToList();
        return new WrittenFile(name, all.Count, Utf8.GetBytes(string.Concat(all)));
    }

    /// <summary>What a manifest and a control file say of the file.</summary>
    public JsonLine Described() => new JsonLine().Text("name", Name).Whole("bytes", Bytes.LongLength).Text("sha256", Sha256);
}

/// <summary>
/// MG4 R24 to R26: an extract, the seven data files and the manifest, as bytes. The lines of a data file are in the ordinal
/// order of their text, so the same records give the same bytes, in whatever order Fineract answered.
/// </summary>
internal sealed class ExtractFiles
{
    public const string ManifestName = "extract.json";

    /// <summary>The number of the form: a change to a file, a member or the order changes it.</summary>
    public const int Form = 1;

    private ExtractFiles(IReadOnlyList<WrittenFile> data, WrittenFile manifest) => (Data, Manifest) = (data, manifest);

    /// <summary>The seven data files, in the ordinal order of their names.</summary>
    public IReadOnlyList<WrittenFile> Data { get; }

    public WrittenFile Manifest { get; }

    public static ExtractFiles Of(BankAsRead bank)
    {
        var data = DataFile.All.Select(name => WrittenFile.Of(name, bank.Records[name])).ToList();
        var manifest = new JsonLine()
            .Whole("form", Form)
            .Text("asAt", Member.Written(bank.AsAt))
            .Array("files", data.Select(file => file.Described()));
        return new ExtractFiles(data, WrittenFile.InThisOrder(ManifestName, [manifest.ToString()]));
    }
}
