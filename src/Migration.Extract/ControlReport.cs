namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R18 to R21: a control report as the legacy side reads it: its date and its lines, each by its kind. It exists only when
/// the text was held to form 2 (LG5 R18), to the date of the extract, to its own sums, and to the two checks that no cleansing
/// rule could explain. It is written from the table of LG5 R18, and shares no code with the legacy tooling (ADR 0001 point 48).
/// </summary>
internal sealed class ControlReport
{
    private ControlReport(DateOnly asAt, IReadOnlyList<ReportLine> lines) => (AsAt, Lines) = (asAt, lines);

    public DateOnly AsAt { get; }

    public IReadOnlyList<ReportLine> Lines { get; }

    /// <summary>The lines of a kind, in the order of the report.</summary>
    public IReadOnlyList<ReportLine> Of(string kind) => [.. Lines.Where(line => line.Kind == kind)];

    /// <summary>Reads the text of a control report for an extract that is as at a date.</summary>
    /// <exception cref="ControlReportRefused">The text is no control report of form 2, is as at another date, or does not agree with itself.</exception>
    public static ControlReport Read(byte[] text, DateOnly asAt) => throw new NotImplementedException();
}

/// <summary>One line of a control report: its number, counted from 1, its kind, and the fields after that word, as they were written.</summary>
internal sealed record ReportLine(int Number, string Kind, IReadOnlyList<string> Fields)
{
    public int Count(int field) => throw new NotImplementedException();

    public decimal Amount(int field) => throw new NotImplementedException();
}

/// <summary>MG9 R19 to R21: a control report that is refused. The message names a line by its number, and never holds its text.</summary>
internal sealed class ControlReportRefused(string why) : Exception(why);
