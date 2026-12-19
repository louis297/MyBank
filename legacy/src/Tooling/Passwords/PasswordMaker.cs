using System.Security.Cryptography;

namespace MyBank.Legacy.Tooling;

/// <summary>A source of random numbers: <see cref="Next"/> gives a number from 0 to <c>bound - 1</c>.</summary>
public interface IRandomSource
{
    int Next(int bound);
}

/// <summary>The operating system's cryptographic random generator (LG1 R13).</summary>
public sealed class CryptographicRandom : IRandomSource
{
    public static readonly CryptographicRandom Instance = new();

    private CryptographicRandom()
    {
    }

    public int Next(int bound) => RandomNumberGenerator.GetInt32(bound);
}

/// <summary>
/// LG1 R13: a password of 24 characters from upper-case letters, lower-case letters, digits and <c>-</c>, at
/// least one of each kind, beginning with a letter, with no character the same as the one before it.
/// </summary>
public static class PasswordMaker
{
    public const int Length = 24;

    public static string Make(IRandomSource random) => string.Empty;
}
