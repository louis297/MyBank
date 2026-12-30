namespace MyBank.Legacy.Tooling;

/// <summary>The kinds of piece of reference data (LG2, "Rules"), with the things of R10 the load checks.</summary>
public enum PieceKind
{
    Currencies,
    Setting,
    WorkingDays,
    Holidays,
    Offices,
    GlAccount,
    TaxComponent,
    TaxGroup,
    Product,

    /// <summary>MG6 R6: the type of client identifier under which Fineract holds a tax number.</summary>
    CodeValue,
}

/// <summary>LG2 R12: whether Fineract holds a piece as the rules give it.</summary>
public enum PieceState
{
    /// <summary>Fineract holds it with every compared field as the rules give it.</summary>
    AsRuled,

    /// <summary>Fineract holds nothing under its key.</summary>
    Missing,

    /// <summary>Anything else.</summary>
    Different,
}

/// <summary>One field of a different piece: what the rule gives, and what Fineract holds.</summary>
public sealed record Difference(string Field, string Ruled, string Held)
{
    public override string ToString() => $"{Field}: the rule gives {Ruled}, Fineract holds {Held}";
}

/// <summary>
/// What was read of one piece: its state, every difference, and the id Fineract gave it when it holds it once.
/// <see cref="Settable"/> marks a piece the load sets when it differs, instead of refusing (R13, R14).
/// </summary>
public sealed record PieceReading(PieceKind Kind, string Key, PieceState State, IReadOnlyList<Difference> Differences, long? Id, bool Settable)
{
    /// <summary>A different piece the load does not set: the load refuses the Fineract that holds it (R13).</summary>
    public bool Refused => State == PieceState.Different && !Settable;
}

/// <summary>LG2 R12: what the load read of every piece.</summary>
public sealed class Reading(IReadOnlyList<PieceReading> pieces, long identifierCodeId)
{
    /// <summary>MG6 R6: Fineract's id of the code <c>Customer Identifier</c>, which the image brings.</summary>
    public long IdentifierCodeId { get; } = identifierCodeId;

    /// <summary>Every piece, in the order of the reads of R12.</summary>
    public IReadOnlyList<PieceReading> Pieces { get; } = pieces;

    /// <summary>The piece of that kind and key.</summary>
    public PieceReading this[PieceKind kind, string key] =>
        Pieces.SingleOrDefault(piece => piece.Kind == kind && piece.Key == key)
        ?? throw new KeyNotFoundException($"No piece {kind} {key} was read.");

    /// <summary>The pieces of that kind.</summary>
    public IEnumerable<PieceReading> Of(PieceKind kind) => Pieces.Where(piece => piece.Kind == kind);

    /// <summary>The different pieces the load refuses (R13).</summary>
    public IEnumerable<PieceReading> Refused => Pieces.Where(piece => piece.Refused);
}
