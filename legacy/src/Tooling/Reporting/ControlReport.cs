namespace MyBank.Legacy.Tooling;

/// <summary>LG5 R3, R4, R7, R14: a report that is refused. It says why, and nothing of it is written.</summary>
public sealed class ReportRefused(string message) : ToolingException(message);

/// <summary>The side of a GL figure (R14).</summary>
public enum GlSide
{
    Debit,
    Credit,
}

/// <summary>
/// LG5 R14: the figure of a GL account of the chart: its side and an amount in its currency. A GL account with no
/// row has the amount zero, on the side of its type.
/// </summary>
public sealed record GlFigure(GlAccount Account, GlSide Side, ExactAmount Amount)
{
    /// <summary>The side on which an account of this type has its figure.</summary>
    public static GlSide SideOf(GlAccountType type) => type is GlAccountType.Asset or GlAccountType.Expense ? GlSide.Debit : GlSide.Credit;
}

/// <summary>Two figures a check compares, and what each is.</summary>
public sealed record CheckPair(string First, ExactAmount FirstAmount, string Second, ExactAmount? SecondAmount)
{
    public bool Agrees => false;
}

/// <summary>
/// LG5 R16: a check, for one currency: its name and the figures it compared. It agrees exactly when every pair is
/// equal. <c>running-balances</c> holds one pair for each GL account of the currency.
/// </summary>
public sealed record Check(string Currency, string Name, IReadOnlyList<CheckPair> Pairs)
{
    public bool Agrees => false;

    /// <summary>R16: its line of the report.</summary>
    public string Line => string.Empty;

    /// <summary>R17: its line on standard error when it differs, with the pairs that differ.</summary>
    public string Explanation => string.Empty;
}

/// <summary>
/// LG5 R18: the control report: <c>D</c>, and the figures and checks of R8 to R16. Its text has the kinds of line in
/// the order of R18, and the lines of one kind in ordinal order, so that the same figures give the same text. It
/// differs when at least one check does.
/// </summary>
public sealed class ControlReport
{
    /// <summary>R18: the number of the form.</summary>
    public const int Form = 1;

    private ControlReport(DateOnly asAt, IReadOnlyList<string> lines, IReadOnlyList<Check> checks)
    {
        AsAt = asAt;
        Lines = lines;
        Checks = checks;
    }

    public DateOnly AsAt { get; }

    /// <summary>The lines of the text, without their line feeds.</summary>
    public IReadOnlyList<string> Lines { get; }

    public IReadOnlyList<Check> Checks { get; }

    /// <summary>R18: the text, each line followed by a line feed.</summary>
    public string Text => string.Empty;

    public bool Differs => false;

    /// <summary>
    /// Makes the report of these figures, or refuses it (R7, R14): an amount or a figure that needs more decimal
    /// places than its currency has, a currency the table does not have, or a row of Fineract's report that names a
    /// <c>glcode</c> the chart does not have, or that has both figures or neither.
    /// </summary>
    public static ControlReport Make(ReportFigures figures) => new(figures.AsAt, [], []);
}
