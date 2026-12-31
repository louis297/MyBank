using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The number that a load gives everything that one package brings (MG3 R5): a whole number from 1 to 999,999. The core writes it on what it takes on, and
/// decides nothing by it but what a repeat is told. That a batch was begun and that it ended is a record of its own (MG5 R9), which no taking on reads.
/// </summary>
public sealed record BatchNumber
{
    private const int Largest = 999_999;

    private BatchNumber(int value) => Value = value;

    public int Value { get; }

    /// <summary>The batch number, or false when the number is none.</summary>
    public static bool TryOf(int value, [NotNullWhen(true)] out BatchNumber? batch)
    {
        batch = value is >= 1 and <= Largest ? new BatchNumber(value) : null;
        return batch is not null;
    }

    /// <summary>The batch number. Throws when the number is none.</summary>
    public static BatchNumber Of(int value) =>
        TryOf(value, out var batch) ? batch : throw new ArgumentOutOfRangeException(nameof(value), value, $"A batch number is a whole number from 1 to {Largest}.");

    /// <summary>The number as six digits, as a posting reference has it.</summary>
    public override string ToString() => Value.ToString("D6", CultureInfo.InvariantCulture);
}
