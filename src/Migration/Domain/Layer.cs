namespace MyBank.Migration.Domain;

/// <summary>
/// One part of the migration reconciliation (MG5 R26 and R27). It passes when each of its figures agrees and it lists no record. Every layer is worked out whatever
/// another one found.
/// </summary>
internal sealed record Layer
{
    public required string Name { get; init; }

    /// <summary>Where its first side is from. The second is always the core.</summary>
    public required string FirstSide { get; init; }

    /// <summary>The numbers that it holds by their SHA-256.</summary>
    public IReadOnlyList<NumbersHeld> Numbers { get; init; } = [];

    /// <summary>Its figures, in the order of their table, and under one name in the ordinal order of their keys.</summary>
    public IReadOnlyList<Figure> Figures { get; init; } = [];

    /// <summary>What it compares record by record.</summary>
    public IReadOnlyList<ComparedRecords> Compared { get; init; } = [];

    /// <summary>How many of its figures differ, and how many records it lists.</summary>
    public int Differing => Numbers.Count(numbers => !numbers.Agrees) + Figures.Count(figure => !figure.Agrees) + Compared.Sum(compared => compared.Differing.Count);

    public bool Passes => Differing == 0;
}

/// <summary>
/// One count or one sum of a layer, with its two sides (MG5 R27). It agrees when the first side with what is stated is the core's side, exactly. There is no tolerance.
/// </summary>
/// <param name="Name">Its name, by the table of its layer.</param>
/// <param name="Keys">What it is of, such as a currency, or nothing.</param>
/// <param name="First">The first side.</param>
/// <param name="Stated">Each change that stands between the two sides, also one of zero.</param>
/// <param name="Core">The core's side, or null when the core has no such figure: it differs then.</param>
internal sealed record Figure(string Name, string Keys, decimal First, IReadOnlyList<StatedChange> Stated, decimal? Core)
{
    /// <summary>The changes added up.</summary>
    public decimal Change => Stated.Sum(change => change.Amount);

    public bool Agrees => Core == First + Change;

    /// <summary>The core's side less what was expected, or null when the core has none.</summary>
    public decimal? Difference => Core - (First + Change);
}

/// <summary>A change between the two sides of a figure, and what states it.</summary>
/// <param name="By">The id of a cleansing rule, or <see cref="OpeningAccruedInterest"/>.</param>
/// <param name="Amount">The change, which may be below zero.</param>
internal sealed record StatedChange(string By, decimal Amount)
{
    /// <summary>The one thing that states a change and is no cleansing rule: the legacy bank's books hold no interest that was not posted (ADR 0010 point 30).</summary>
    public const string OpeningAccruedInterest = "opening-accrued-interest";
}

/// <summary>Numbers of customers or of accounts, held by their SHA-256: that they are the same ones, and not only as many.</summary>
/// <param name="Of"><c>customers</c> or <c>accounts</c>.</param>
/// <param name="ControlTotal">The SHA-256 of the control total.</param>
/// <param name="Core">That of the numbers that the core gives, with those that a cleansing rule names as left out.</param>
internal sealed record NumbersHeld(string Of, string ControlTotal, string Core)
{
    public bool Agrees => ControlTotal == Core;
}

/// <summary>Records of the package that were set against the core one by one.</summary>
/// <param name="Of"><c>customers</c>, <c>accounts</c> or <c>interest</c>.</param>
/// <param name="InThePackage">How many the package holds.</param>
/// <param name="InTheCore">How many the core holds of the batch.</param>
/// <param name="Differing">Each that differs, in the ordinal order of the numbers.</param>
internal sealed record ComparedRecords(string Of, int InThePackage, int InTheCore, IReadOnlyList<DifferingRecord> Differing);

/// <summary>A record that the core holds otherwise than the package.</summary>
/// <param name="Kind"><c>customer</c> or <c>account</c>.</param>
/// <param name="Number">Its number.</param>
/// <param name="Words">One for each thing that differs. It is never empty.</param>
internal sealed record DifferingRecord(string Kind, string Number, IReadOnlyList<DifferingWord> Words);

/// <summary>One thing that differs. A name, a tax number and a stated reason are never said: the word says that they differ.</summary>
/// <param name="Word">What differs.</param>
/// <param name="Figures">For an amount, the package's and then the core's, which is null when the core has none. Null for any other word.</param>
internal sealed record DifferingWord(string Word, (decimal Package, decimal? Core)? Figures = null);
