using System.Security.Cryptography;

namespace MyBank.Channels.Domain;

/// <summary>The SHA-256 of a secret (CH7 R8): what the bank keeps of it.</summary>
public sealed class SecretHash
{
    private readonly byte[] _bytes;

    private SecretHash(byte[] bytes) => _bytes = bytes;

    /// <summary>The hash that a row holds.</summary>
    public static SecretHash Of(byte[] bytes) => new([.. bytes]);

    public byte[] ToBytes() => [.. _bytes];

    /// <summary>Whether two hashes are equal, in a time that does not depend on where they differ (R10).</summary>
    public bool Matches(SecretHash other) => CryptographicOperations.FixedTimeEquals(_bytes, other._bytes);
}
