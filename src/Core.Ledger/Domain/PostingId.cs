using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The id that the core gives a posting (ADR 0008 point 8, CL3 R17). It only grows, may have gaps, and orders nothing.</summary>
public sealed record PostingId
{
    private PostingId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. False when the number is none.</summary>
    public static bool TryOf(long value, [NotNullWhen(true)] out PostingId? postingId)
    {
        postingId = value >= 1 ? new PostingId(value) : null;
        return postingId is not null;
    }

    /// <summary>The id. Throws when the number is none.</summary>
    public static PostingId Of(long value) =>
        TryOf(value, out var postingId) ? postingId : throw new ArgumentOutOfRangeException(nameof(value), value, "A posting id is 1 or above.");

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
