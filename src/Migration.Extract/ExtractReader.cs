using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R2: the one reader of an extract. It holds the folder to its manifest, each line to the table of its file, and the
/// records to each other, before it gives a record. It writes nothing.
/// </summary>
internal static class ExtractReader
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <exception cref="ExtractRefused">The folder is no extract, or one that does not agree with itself.</exception>
    public static async Task<ExtractAsRead> Read(string folder)
    {
        var manifestFile = Path.Combine(folder, ExtractFiles.ManifestName);
        if (!File.Exists(manifestFile))
        {
            throw new ExtractRefused(ExtractFiles.ManifestName, null, $"{folder} has no such file, and is not an extract");
        }

        // Each file is read once: what is parsed is what was held to the manifest.
        var bytes = await File.ReadAllBytesAsync(manifestFile);
        var (asAt, files) = ReadManifest(bytes);
        var data = new Dictionary<string, byte[]>();
        foreach (var name in DataFile.All)
        {
            data.Add(name, await ReadDataFile(folder, name, files[name]));
        }

        var records = data.ToDictionary(file => file.Key, file => ReadRecords(file.Key, file.Value));
        HoldToEachOther(records);
        return new ExtractAsRead(asAt, Convert.ToHexStringLower(SHA256.HashData(bytes)), records);
    }

    /// <summary>MG4 R25: the form, the date, and the size and the SHA-256 of each of the seven files.</summary>
    private static (DateOnly AsAt, IReadOnlyDictionary<string, (long Bytes, string Sha256)> Files) ReadManifest(byte[] bytes)
    {
        using var manifest = Parse(bytes) ?? throw Refused("it is no JSON");
        var root = manifest.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Refused("it is no JSON object");
        }

        if (!root.TryGetProperty("form", out var form) || form.ValueKind != JsonValueKind.Number || !form.TryGetInt32(out var number) || number != ExtractFiles.Form)
        {
            throw Refused(FormattableString.Invariant($"it is not of the form {ExtractFiles.Form}, the one that is read"));
        }

        if (!root.TryGetProperty("asAt", out var asAt) || TextOf(asAt) is not { } date || !TryDate(date, out var day))
        {
            throw Refused("its asAt is no date");
        }

        var files = new Dictionary<string, (long, string)>();
        if (root.TryGetProperty("files", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in list.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object
                    || !file.TryGetProperty("name", out var name) || TextOf(name) is not { } named
                    || !file.TryGetProperty("bytes", out var size) || size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out var length)
                    || !file.TryGetProperty("sha256", out var hash) || TextOf(hash) is not { } sha256
                    || !files.TryAdd(named, (length, sha256)))
                {
                    throw Refused("one of its files has no name, size and SHA-256 of its own");
                }
            }
        }

        return files.Keys.Order(StringComparer.Ordinal).SequenceEqual(DataFile.All) ? (day, files) : throw Refused("it does not name the seven data files, and no other");

        static ExtractRefused Refused(string why) => new(ExtractFiles.ManifestName, null, why);
    }

    private static async Task<byte[]> ReadDataFile(string folder, string name, (long Bytes, string Sha256) manifest)
    {
        var file = Path.Combine(folder, name);
        if (!File.Exists(file))
        {
            throw new ExtractRefused(name, null, "the manifest names it, and it is not there");
        }

        var bytes = await File.ReadAllBytesAsync(file);
        if (bytes.LongLength != manifest.Bytes)
        {
            throw new ExtractRefused(name, null, FormattableString.Invariant($"it has {bytes.LongLength} bytes, and the manifest says {manifest.Bytes}"));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes)) == manifest.Sha256 ? bytes : throw new ExtractRefused(name, null, "its SHA-256 is not the one that the manifest gives");
    }

    private static IReadOnlyList<ReadRecord> ReadRecords(string file, byte[] bytes)
    {
        var records = new List<ReadRecord>();
        for (var start = 0; start < bytes.Length;)
        {
            var end = Array.IndexOf(bytes, (byte)'\n', start);
            if (end < 0)
            {
                throw new ExtractRefused(file, records.Count + 1, "it does not end with a line feed");
            }

            records.Add(ReadRecord(file, records.Count + 1, bytes.AsMemory(start, end - start)));
            start = end + 1;
        }

        return records;
    }

    private static ReadRecord ReadRecord(string file, int line, ReadOnlyMemory<byte> bytes)
    {
        using var document = Parse(bytes) ?? throw new ExtractRefused(file, line, "it is no JSON");
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new ExtractRefused(file, line, "it is no JSON object");
        }

        var table = ExtractTables.Of(file);
        var members = document.RootElement.EnumerateObject().ToList();
        for (var at = 0; at < table.Count; at++)
        {
            if (at >= members.Count || !members[at].NameEquals(table[at].Name))
            {
                throw new ExtractRefused(file, line, $"the member {table[at].Name} is not there, or not in its place");
            }
        }

        if (members.Count > table.Count)
        {
            throw new ExtractRefused(file, line, "it has a member that its table does not have");
        }

        var values = new Dictionary<string, object?>();
        foreach (var (member, value) in table.Zip(members, (member, held) => (member, held.Value)))
        {
            values.Add(member.Name, value.ValueKind == JsonValueKind.Null && member.MayBeNull
                ? null
                : ValueOf(member.Form, value) ?? throw new ExtractRefused(file, line, $"the member {member.Name} is not {Named(member.Form)}"));
        }

        if (file == DataFile.Transactions && (string?)values["transactionType"] == ExtractTables.Hold != values["released"] is not null)
        {
            throw new ExtractRefused(file, line, "the member released is true or false for a hold, and null for any other transaction");
        }

        return new ReadRecord(values);
    }

    /// <summary>What stands there, in the form that the table gives, or null when it is in another.</summary>
    private static object? ValueOf(MemberForm form, JsonElement value) => form switch
    {
        MemberForm.Text => TextOf(value),
        MemberForm.Date => TextOf(value) is { } text && TryDate(text, out var day) ? day : null,
        MemberForm.Amount => TextOf(value) is { } text ? ReadAmount.Of(text) : null,
        MemberForm.Flag => value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null },
        MemberForm.Whole => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null,
        MemberForm.Pairs => PairsOf(value),
        _ => throw new InvalidOperationException(),
    };

    private static IReadOnlyList<(string Name, string Value)>? PairsOf(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var pairs = new List<(string, string)>();
        foreach (var pair in value.EnumerateObject())
        {
            if (TextOf(pair.Value) is not { } text)
            {
                return null;
            }

            pairs.Add((pair.Name, text));
        }

        return pairs;
    }

    private static string Named(MemberForm form) => form switch
    {
        MemberForm.Text => "a text",
        MemberForm.Date => "a date, as yyyy-MM-dd",
        MemberForm.Amount => "an amount as text: digits with an optional minus sign and point, and no more of them than are kept exactly",
        MemberForm.Flag => "true or false",
        MemberForm.Whole => "a whole number",
        MemberForm.Pairs => "an object of texts",
        _ => throw new InvalidOperationException(),
    };

    /// <summary>A line or a manifest as JSON, or null when it is none. What the parser says of it holds pieces of it, and is dropped.</summary>
    private static JsonDocument? Parse(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            return JsonDocument.Parse(Utf8.GetString(bytes.Span));
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException)
        {
            return null;
        }
    }

    private static string? TextOf(JsonElement value)
    {
        try
        {
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            // Half of a character, written with an escape.
            return null;
        }
    }

    private static bool TryDate(string text, out DateOnly day) =>
        DateOnly.TryParseExact(text, Member.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

    /// <summary>R2, last: no key is empty and none is there twice, and what a record names is in the extract.</summary>
    private static void HoldToEachOther(IReadOnlyDictionary<string, IReadOnlyList<ReadRecord>> records)
    {
        var customers = Keys(DataFile.Customers, "externalId");
        var products = Keys(DataFile.Products, "shortName");
        var accounts = Keys(DataFile.Accounts, "externalId");
        Keys(DataFile.GlAccounts, "glCode");
        Names(DataFile.Identifiers, "client", customers, "customer");
        Names(DataFile.Accounts, "client", customers, "customer");
        Names(DataFile.Accounts, "product", products, "product");
        Names(DataFile.Transactions, "account", accounts, "account");

        HashSet<string> Keys(string file, string member)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (record, at) in records[file].Select((record, at) => (record, at)))
            {
                var key = record.Text(member);
                if (key.Length == 0)
                {
                    throw new ExtractRefused(file, at + 1, $"its key {member} is empty");
                }

                if (!keys.Add(key))
                {
                    throw new ExtractRefused(file, at + 1, $"a line before it has the same {member}");
                }
            }

            return keys;
        }

        void Names(string file, string member, HashSet<string> keys, string what)
        {
            foreach (var (record, at) in records[file].Select((record, at) => (record, at)))
            {
                if (!keys.Contains(record.Text(member)))
                {
                    throw new ExtractRefused(file, at + 1, $"its {member} is no {what} of the extract");
                }
            }
        }
    }
}
