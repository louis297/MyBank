namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// Draws from a seed (CL6 R19): one seed gives the same draws on every machine and with every version of .NET. It is SplitMix64, a few lines
/// of whole-number arithmetic. It is good for making test business, and for nothing that must not be guessed.
/// </summary>
internal sealed class SeededDraws(ulong seed)
{
    private ulong _state = seed;

    /// <summary>A whole number that is not below the least and not above the most.</summary>
    public int Between(int least, int most)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(least, most);
        return (int)(least + (long)(Next() % (ulong)((long)most - least + 1)));
    }

    /// <summary>True for one draw in so many.</summary>
    public bool OneIn(int many) => Between(1, many) == 1;

    /// <summary>One of these.</summary>
    public T Of<T>(IReadOnlyList<T> these) => these[Between(0, these.Count - 1)];

    private ulong Next()
    {
        unchecked
        {
            _state += 0x9E3779B97F4A7C15;
            var mixed = _state;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
            return mixed ^ (mixed >> 31);
        }
    }
}
