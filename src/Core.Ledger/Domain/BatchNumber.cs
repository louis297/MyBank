using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The number that a load gives everything that one package brings (MG3 R5): a whole number from 1 to 999,999. The core writes it on what it takes on, and
/// decides nothing by it but what a repeat is told. It keeps no record of a batch itself.
/// </summary>
public sealed record BatchNumber
{
    private BatchNumber(int value) => Value = value;

    public int Value { get; }

    /// <summary>The batch number, or false when the number is none.</summary>
    public static bool TryOf(int value, [NotNullWhen(true)] out BatchNumber? batch) => throw new NotImplementedException();

    /// <summary>The batch number. Throws when the number is none.</summary>
    public static BatchNumber Of(int value) => throw new NotImplementedException();

    /// <summary>The number as six digits, as a posting reference has it.</summary>
    public override string ToString() => throw new NotImplementedException();
}
