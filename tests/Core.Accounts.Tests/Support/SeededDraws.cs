namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// Draws from a seed (CL6 R19): one seed gives the same draws on every machine and with every version of .NET. It is SplitMix64, a few lines
/// of whole-number arithmetic. It is good for making test business, and for nothing that must not be guessed.
/// </summary>
internal sealed class SeededDraws(ulong seed)
{
    /// <summary>A whole number that is not below the least and not above the most.</summary>
    public int Between(int least, int most) => throw new NotImplementedException($"{seed}");

    /// <summary>True for one draw in so many.</summary>
    public bool OneIn(int many) => throw new NotImplementedException();

    /// <summary>One of these.</summary>
    public T Of<T>(IReadOnlyList<T> these) => throw new NotImplementedException();
}
