namespace MyBank.Migration.Extract.Domain;

/// <summary>
/// MG9 R1: the number of a migration batch, as the legacy side reads it from an argument: a whole number from 1 to 999,999, in
/// digits, with no sign and no zero before them (MG3 R5). Whether one was loaded, only a load knows (ADR 0010 point 42).
/// </summary>
internal sealed record BatchNumber
{
    private BatchNumber(int value) => Value = value;

    public int Value { get; }

    /// <summary>The batch number that a text spells, or null when it spells none.</summary>
    public static BatchNumber? Read(string text) => throw new NotImplementedException();
}
