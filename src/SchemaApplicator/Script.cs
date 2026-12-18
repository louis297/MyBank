using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MyBank.SchemaApplicator;

/// <summary>A schema script: a file name and the bytes of the file (SK2 R3).</summary>
public sealed partial class Script
{
    private const int LongestName = 100;

    public Script(string fileName, byte[] bytes)
    {
        FileName = fileName;
        Bytes = bytes;
        Number = HasValidName(fileName) ? int.Parse(fileName[..4], CultureInfo.InvariantCulture) : null;
        Hash = SHA256.HashData(WithoutCarriageReturns(bytes));
    }

    public string FileName { get; }

    public byte[] Bytes { get; }

    /// <summary>The four digits of the name read as a number, or null when the name is not of the right form.</summary>
    public int? Number { get; }

    /// <summary>The SHA-256 of the bytes, after every CR LF pair has been replaced by LF.</summary>
    public byte[] Hash { get; }

    /// <summary>True when a file name is NNNN_short_title.sql and at most 100 characters long.</summary>
    public static bool HasValidName(string fileName) =>
        fileName.Length <= LongestName && NameForm().IsMatch(fileName);

    private static byte[] WithoutCarriageReturns(byte[] bytes)
    {
        var result = new List<byte>(bytes.Length);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == '\r' && i + 1 < bytes.Length && bytes[i + 1] == '\n')
            {
                continue;
            }

            result.Add(bytes[i]);
        }

        return [.. result];
    }

    [GeneratedRegex("^[0-9]{4}_[a-z0-9]+(_[a-z0-9]+)*\\.sql$", RegexOptions.CultureInvariant)]
    private static partial Regex NameForm();
}
