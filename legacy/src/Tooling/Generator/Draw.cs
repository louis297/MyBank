using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R3, R4: a draw, the only way the generator gets a number from the seed. Its value is the first eight bytes of
/// the SHA-256 of <c>&lt;seed&gt;/&lt;name&gt;</c> in UTF-8, read as an unsigned number with the first byte highest.
/// Two draws never share a name, so a value does not depend on the order in which draws are made. No random number
/// generator of the runtime is used: its sequence is not promised to stay the same from one version to the next.
/// </summary>
public sealed record Draw(int Seed, string Name)
{
    /// <summary>The number the seed and the name give.</summary>
    public ulong Value
    {
        get
        {
            var text = Seed.ToString(CultureInfo.InvariantCulture) + "/" + Name;
            Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
            SHA256.HashData(Encoding.UTF8.GetBytes(text), hash);
            return BinaryPrimitives.ReadUInt64BigEndian(hash);
        }
    }

    /// <summary>A draw from <paramref name="low"/> to <paramref name="high"/>: both ends can come out.</summary>
    public long Between(long low, long high)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(low, high);
        return low + (long)(Value % (ulong)(high - low + 1));
    }

    /// <summary>One chance in <paramref name="n"/>: the value modulo n is zero.</summary>
    public bool OneIn(int n)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 1);
        return Value % (ulong)n == 0;
    }
}
