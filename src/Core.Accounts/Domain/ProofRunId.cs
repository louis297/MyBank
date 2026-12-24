using System.Globalization;

namespace MyBank.Core.Accounts.Domain;

/// <summary>The id that the core gives a proof run (CL6 R9). It may have gaps. The proof run with the highest is the last.</summary>
public sealed record ProofRunId
{
    private ProofRunId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. Throws when the number is none.</summary>
    public static ProofRunId Of(long value) =>
        value >= 1 ? new ProofRunId(value) : throw new ArgumentOutOfRangeException(nameof(value), value, "A proof run id is 1 or above.");

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
