using System.Globalization;
using System.Text;
using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R19: the form of a control report, which is form 2 of LG5 R18: its kinds of line in their order, the fields of each, and
/// which lines are always there. A text that is not of it is refused by the number of the line, before a figure is taken.
/// </summary>
internal static class ControlReportForm
{
    /// <summary>The number of the form that is read. A change of the form is a change here and in the legacy tooling.</summary>
    private const string Number = "2";

    /// <summary>The most decimal places that the report gives an amount (LG5 R7).</summary>
    private const int MostPlaces = 6;

    private const string NoDate = "none";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly string[] Currencies = [.. MappingCurrency.All.Select(currency => currency.Code)];

    private static readonly string[] Checks = [ReportKind.DepositsCheck, ReportKind.MovementsCheck, ReportKind.RunningBalancesCheck, ReportKind.TrialBalanceCheck];

    /// <summary>
    /// The table of LG5 R18, in its order. A line is for the thing that its first fields name, and there is one for each. Where
    /// <c>Always</c> is given it lists them, in the ordinal order of their text: those lines are there, and no other.
    /// </summary>
    private static readonly IReadOnlyList<LineKind> Kinds =
    [
        new(ReportKind.Form, 0, [Form], [string.Empty]),
        new(ReportKind.AsAt, 0, [Date], [string.Empty]),
        new(ReportKind.Customers, 2, [Word, Word, CountOfSome]),
        new(ReportKind.CustomerNumbers, 0, [Count, Sha256], [string.Empty]),
        new(ReportKind.TaxNumbers, 0, [Count], [string.Empty]),
        new(ReportKind.Accounts, 3, [Word, Currency, Word, CountOfSome]),
        new(ReportKind.Blocked, 1, [Word, CountOfSome]),
        new(ReportKind.AccountNumbers, 0, [Count, Sha256], [string.Empty]),
        new(ReportKind.Transactions, 2, [Date, Word, CountOfSome]),
        new(ReportKind.Reversed, 2, [Date, Word, CountOfSome]),
        new(ReportKind.Sum, 2, [Currency, Word, CountOfSome, Amount]),
        new(ReportKind.Balances, 1, [Currency, Count, Amount], Currencies),
        new(ReportKind.OnHold, 1, [Currency, Count, Amount], Currencies),
        new(ReportKind.InterestNotPosted, 1, [Currency, Amount], Currencies),
        new(ReportKind.InterestAsAt, 2, [Currency, DateOrNone, CountOfSome, Amount]),
        new(ReportKind.Gl, 1, [Word, Side, Amount], [.. Mapping.GlAccounts.Select(row => row.Code)]),
        new(ReportKind.TrialBalance, 1, [Currency, Amount, Amount], Currencies),
        new(ReportKind.Check, 2, [Currency, Word, Verdict], [.. Currencies.SelectMany(currency => Checks.Select(check => $"{currency} {check}"))]),
    ];

    /// <exception cref="ControlReportRefused">The text is not of the form.</exception>
    public static IReadOnlyList<ReportLine> Read(byte[] text)
    {
        var lines = LinesOf(text);
        var read = new List<ReportLine>();
        foreach (var kind in Kinds)
        {
            ReadKind(kind, lines, read);
        }

        return read.Count == lines.Count ? read : throw new ControlReportRefused(read.Count + 1, "it is of no kind of form 2, or not in its place");
    }

    private static List<string> LinesOf(byte[] bytes)
    {
        string text;
        try
        {
            text = Utf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new ControlReportRefused("The control report is no text in UTF-8.");
        }

        if (text.StartsWith('\uFEFF'))
        {
            throw new ControlReportRefused(1, "it begins with a byte order mark");
        }

        var lines = text.Split('\n').ToList();
        if (lines[^1].Length > 0)
        {
            throw new ControlReportRefused(lines.Count, "it does not end with a line feed");
        }

        lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    /// <summary>Reads the lines of one kind from the place that the reading has come to.</summary>
    private static void ReadKind(LineKind kind, List<string> lines, List<ReportLine> read)
    {
        var (first, named) = (read.Count, new HashSet<string>(StringComparer.Ordinal));
        while (read.Count < lines.Count && lines[read.Count].Split(' ') is var parts && parts[0] == kind.Word)
        {
            var line = new ReportLine(read.Count + 1, kind.Word, parts[1..]);
            if (WhatIsWrong(kind, line.Fields) is { } wrong)
            {
                throw new ControlReportRefused(line, wrong);
            }

            if (read.Count > first && string.CompareOrdinal(lines[read.Count - 1], lines[read.Count]) >= 0)
            {
                throw new ControlReportRefused(line, $"the lines {kind.Word} are not in the order of their text");
            }

            var name = string.Join(' ', line.Fields.Take(kind.Named));
            var at = read.Count - first;
            if (kind.Always is { } always && (at >= always.Count || always[at] != name))
            {
                throw new ControlReportRefused(line, at < always.Count ? Belongs(kind, always[at]) : $"it is one line {kind.Word} too many");
            }

            if (!named.Add(name))
            {
                throw new ControlReportRefused(line, $"a line {kind.Word} before it is for the same");
            }

            read.Add(line);
        }

        if (kind.Always is { } there && read.Count - first < there.Count)
        {
            throw new ControlReportRefused(read.Count + 1, Belongs(kind, there[read.Count - first]));
        }
    }

    private static string Belongs(LineKind kind, string name) => $"the line {(name.Length == 0 ? kind.Word : $"{kind.Word} {name}")} belongs here";

    private static string? WhatIsWrong(LineKind kind, IReadOnlyList<string> fields)
    {
        // The verdict of a check is the one form that takes more than one field: it is the last of its line.
        var takesTheRest = kind.Fields[^1] == Verdict;
        if (takesTheRest ? fields.Count < kind.Fields.Count : fields.Count != kind.Fields.Count)
        {
            return FormattableString.Invariant($"a line {kind.Word} has {kind.Fields.Count} fields after that word, with one space between them");
        }

        for (var at = 0; at < kind.Fields.Count; at++)
        {
            if (!kind.Fields[at](fields, at))
            {
                return FormattableString.Invariant($"field {at + 1} after the word {kind.Word} is not in its form");
            }
        }

        return null;
    }

    private static bool Form(IReadOnlyList<string> fields, int at) => fields[at] == Number;

    private static bool Date(IReadOnlyList<string> fields, int at) =>
        DateOnly.TryParseExact(fields[at], Member.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static bool DateOrNone(IReadOnlyList<string> fields, int at) => fields[at] == NoDate || Date(fields, at);

    private static bool Word(IReadOnlyList<string> fields, int at) => fields[at].Length > 0 && !fields[at].Any(c => char.IsWhiteSpace(c) || char.IsControl(c));

    private static bool Currency(IReadOnlyList<string> fields, int at) => MappingCurrency.Find(fields[at]) is not null;

    private static bool Side(IReadOnlyList<string> fields, int at) => fields[at] is GlRow.Debit or GlRow.Credit;

    private static bool Count(IReadOnlyList<string> fields, int at) =>
        int.TryParse(fields[at], NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count.ToString(CultureInfo.InvariantCulture) == fields[at];

    /// <summary>A line that is there for what occurs counts at least one: one that would count none is left out (LG5 R18).</summary>
    private static bool CountOfSome(IReadOnlyList<string> fields, int at) => Count(fields, at) && fields[at] != "0";

    private static bool Sha256(IReadOnlyList<string> fields, int at) => fields[at].Length == 64 && fields[at].All(char.IsAsciiHexDigitLower);

    private static bool Amount(IReadOnlyList<string> fields, int at) => IsAmount(fields[at]);

    /// <summary>
    /// LG5 R7: the decimal places of the currency, and more, up to six, only as far as the last is no zero. A minus sign stands
    /// before an amount below zero and before no other, and no zero before the first digit.
    /// </summary>
    private static bool IsAmount(string text) =>
        ReadAmount.Of(text) is { } amount
        && text.IndexOf('.', StringComparison.Ordinal) is > 0 and var point
        && (text.Length - point - 1) is var places and >= MappingCurrency.DecimalPlaces and <= MostPlaces
        && (places == MappingCurrency.DecimalPlaces || text[^1] != '0')
        && text.StartsWith('-') == amount.Value < 0
        && text.TrimStart('-') is var digits && (digits[0] != '0' || digits[1] == '.');

    /// <summary>LG5 R16 and MG6 R34: that a check agrees; or that it differs, and then the two figures or the GL accounts that do.</summary>
    private static bool Verdict(IReadOnlyList<string> fields, int at)
    {
        var compared = fields.Skip(at + 1).ToList();
        return fields[at] == ReportLine.AgreesWord ? compared.Count == 0
            : fields[at] == ReportLine.DiffersWord
                && (fields[at - 1] == ReportKind.RunningBalancesCheck
                    ? compared.Count > 0 && compared.All(code => Mapping.GlAccounts.Any(row => row.Code == code))
                    : compared.Count == 2 && compared.All(IsAmount));
    }

    /// <summary>
    /// One row of the table: the word that begins the line, how many fields after it name what the line is for, the form of each
    /// field, and the names of the lines that are always there, where the row says always.
    /// </summary>
    private sealed record LineKind(string Word, int Named, IReadOnlyList<Func<IReadOnlyList<string>, int, bool>> Fields, IReadOnlyList<string>? Always = null);
}
