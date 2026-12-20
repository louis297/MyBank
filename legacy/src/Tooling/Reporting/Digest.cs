using System.Security.Cryptography;
using System.Text;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG5 R8, R9, R18: a count of external ids and their SHA-256: that of the ids, each followed by a line feed, in
/// ordinal order, in UTF-8, written as 64 hexadecimal digits in lower case. The same ids in any order give the same
/// digest, and no id gives the count zero and the SHA-256 of nothing.
/// </summary>
public sealed record Digest(int Count, string Sha256)
{
    public static Digest Of(IEnumerable<string> ids)
    {
        var ordered = ids.Order(StringComparer.Ordinal).ToList();
        var text = string.Concat(ordered.Select(id => id + "\n"));
        return new Digest(ordered.Count, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
    }
}
