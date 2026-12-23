using System.Security.Cryptography;

namespace MyBank.Channels.Intake;

/// <summary>Entry ids (CH2 R30), and statement ids in the same form (CH8 R10): 32 hexadecimal digits in lower case, from 16 bytes of the operating system's random number generator.</summary>
public static class EntryIds
{
    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}
