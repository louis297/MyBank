namespace MyBank.Primitives;

/// <summary>
/// How an unrounded amount becomes money when it lies between two minor units (ADR 0004 points 23 to 25, PE2 R3). Whoever rounds names it:
/// no value of it is a default, and one that is not listed here rounds nothing.
/// </summary>
public enum RoundingMode
{
    /// <summary>To the nearest minor unit, and a half goes away from zero: 0.125 becomes 0.13, and -0.125 becomes -0.13.</summary>
    HalfAwayFromZero = 1,
}
