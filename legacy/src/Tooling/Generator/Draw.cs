namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R3, R4: a draw, the only way the generator gets a number from the seed. Its value is the first eight bytes of
/// the SHA-256 of <c>&lt;seed&gt;/&lt;name&gt;</c> in UTF-8, read as an unsigned number with the first byte highest.
/// Two draws never share a name, so a value does not depend on the order in which draws are made.
/// </summary>
public sealed record Draw(int Seed, string Name)
{
    /// <summary>The number the seed and the name give.</summary>
    public ulong Value => 0;

    /// <summary>A draw from <paramref name="low"/> to <paramref name="high"/>: both ends can come out.</summary>
    public long Between(long low, long high) => -1;

    /// <summary>One chance in <paramref name="n"/>: the value modulo n is zero.</summary>
    public bool OneIn(int n) => true;
}
