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

    private const string Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Lower = "abcdefghijklmnopqrstuvwxyz";
    private const string Digits = "0123456789";
    private const string Dash = "-";
    private const string Letters = Upper + Lower;
    private const string All = Letters + Digits + Dash;

    private static readonly string[] Kinds = [Upper, Lower, Digits, Dash];

    /// <summary>
    /// Draws characters one by one, each from the allowed characters less the one before it, so no two in a row
    /// are equal whatever the source gives. A password that lacks a kind is thrown away and drawn again.
    /// </summary>
    public static string Make(IRandomSource random)
    {
        var password = new char[Length];
        while (true)
        {
            for (var i = 0; i < Length; i++)
            {
                var pool = i == 0 ? Letters : All;
                if (i > 0)
                {
                    pool = pool.Replace(password[i - 1].ToString(), string.Empty, StringComparison.Ordinal);
                }

                password[i] = pool[random.Next(pool.Length)];
            }

            if (Kinds.All(kind => password.Any(kind.Contains)))
            {
                return new string(password);
            }
        }
    }
}
