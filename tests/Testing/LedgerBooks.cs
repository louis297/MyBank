using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace MyBank.Testing;

/// <summary>
/// The check of the ledger (CL3 R28, CL4 R16, CL6 R18, MG3 R34, ADR 0008 point 50), written once. A test that posts runs it on its database after its own
/// assertions, and with it the check of the history (<see cref="BusinessDateHistory"/>) and that of the subledger
/// (<see cref="SubledgerBooks"/>).
/// </summary>
public static partial class LedgerBooks
{
    /// <summary>
    /// What is wrong with the postings and with the dates of the chart, each as one line that names a posting or a GL account, or nothing.
    /// Each posting has two lines or more, at the places from 1 with no gap, and balances for each currency; each line is as its GL account
    /// is; each posting was booked on a business date of the core, and counts from no later date and from none before the first business
    /// date; each reversal has the kind, the value date and the lines of the posting it names, with the sides exchanged, and names no
    /// reversal; and no posting was booked before a GL account of its lines was opened, nor a GL account opened before its currency was kept.
    /// An opening posting has two lines, names one account at most, counts from its booking date, reverses none and is not reversed, and has a reference that says
    /// what it opened. No other posting has a reference of a taking on, but that of a page's opening accrued interest.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the ledger, whose code it checks.</remarks>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot);
        var dates = await Dates(connection, transaction);
        var postings = await Postings(connection, transaction);
        foreach (var line in await Lines(connection, transaction))
        {
            postings[line.PostingId].Lines.Add(line);
        }

        var reversals = postings.Values.Where(posting => posting.Reverses is not null).ToLookup(posting => posting.Reverses!.Value);
        var problems = await OfTheChart(connection, transaction);
        foreach (var posting in postings.Values)
        {
            problems.AddRange(OfItsLines(posting).Concat(OfItsDates(posting, dates)).Concat(OfAReversal(posting, postings)).Concat(OfATakingOn(posting, postings, reversals[posting.Id])).Select(problem => $"{posting}: {problem}"));
        }

        return problems;
    }

    private static IEnumerable<string> OfItsLines(Posting posting)
    {
        if (posting.Lines.Count < 2)
        {
            yield return $"it has {posting.Lines.Count} lines.";
        }

        foreach (var currency in posting.Lines.GroupBy(line => line.Currency))
        {
            var (debits, credits) = (Sum(currency, "debit"), Sum(currency, "credit"));
            if (debits != credits)
            {
                yield return Invariant($"its debits in {currency.Key} are {debits}, and its credits {credits}.");
            }
        }

        if (!posting.Lines.Select(line => line.Place).SequenceEqual(Enumerable.Range(1, posting.Lines.Count)))
        {
            yield return $"its places are {string.Join(", ", posting.Lines.Select(line => line.Place))}.";
        }

        foreach (var line in posting.Lines)
        {
            if (line.Currency != line.GlAccountCurrency)
            {
                yield return $"its line {line.Place} is in {line.Currency}, and the GL account in {line.GlAccountCurrency}.";
            }

            if (line.AccountId is null == line.GlAccountHasSubledger)
            {
                yield return $"its line {line.Place} names {(line.AccountId is null ? "no account" : "an account")}, and the GL account has {(line.GlAccountHasSubledger ? "a" : "no")} subledger.";
            }
        }
    }

    private static IEnumerable<string> OfItsDates(Posting posting, SortedSet<DateOnly> dates)
    {
        if (posting.ValueDate > posting.BookingDate)
        {
            yield return $"its value date {Text(posting.ValueDate)} is after its booking date {Text(posting.BookingDate)}.";
        }

        // The history begins with the first business date, to which the check of the history holds it.
        if (dates.Count > 0 && posting.ValueDate < dates.Min)
        {
            yield return $"its value date {Text(posting.ValueDate)} is before the first business date {Text(dates.Min)}.";
        }

        if (dates.Count > 0 && posting.BookingDate > dates.Max)
        {
            yield return $"its booking date {Text(posting.BookingDate)} is after the business date {Text(dates.Max)}.";
        }
        else if (!dates.Contains(posting.BookingDate))
        {
            yield return $"its booking date {Text(posting.BookingDate)} is no date of the history of the business date.";
        }

        foreach (var (number, openedOn) in posting.Lines.Where(line => posting.BookingDate < line.GlAccountOpenedOn).Select(line => (line.GlAccountNumber, line.GlAccountOpenedOn)).Distinct())
        {
            yield return $"its booking date {Text(posting.BookingDate)} is before {Text(openedOn)}, on which the GL account {number} was opened.";
        }
    }

    private static IEnumerable<string> OfAReversal(Posting posting, Dictionary<long, Posting> postings)
    {
        if (posting.Reverses is not { } id)
        {
            yield break;
        }

        var reversed = postings[id];
        if (reversed.Reverses is not null)
        {
            yield return $"it reverses {reversed}, which is a reversal.";
        }

        if (posting.Kind != reversed.Kind)
        {
            yield return $"its kind is {posting.Kind}, and that of {reversed}, which it reverses, is {reversed.Kind}.";
        }

        if (posting.ValueDate != reversed.ValueDate)
        {
            yield return $"its value date is {Text(posting.ValueDate)}, and that of {reversed}, which it reverses, is {Text(reversed.ValueDate)}.";
        }

        if (!posting.Lines.Select(line => line.Content).SequenceEqual(reversed.Lines.Select(line => line.Exchanged)))
        {
            yield return $"its lines are not those of {reversed}, which it reverses, with the sides exchanged.";
        }
    }

    /// <summary>What is wrong with an opening posting, and with a reference of a taking on (MG3 R34).</summary>
    private static IEnumerable<string> OfATakingOn(Posting posting, Dictionary<long, Posting> postings, IEnumerable<Posting> reversals)
    {
        if (posting.Kind != "opening")
        {
            if (posting.Reference.StartsWith("OPN-", StringComparison.Ordinal) && !(posting.Kind == "accrual" && OfAPageOfInterest().IsMatch(posting.Reference)))
            {
                yield return $"it is no opening posting, and has a reference of a taking on: its kind is {posting.Kind}.";
            }

            yield break;
        }

        if (posting.Lines.Count != 2)
        {
            yield return $"it is an opening posting, and has {posting.Lines.Count} lines.";
        }

        if (posting.ValueDate != posting.BookingDate)
        {
            yield return $"it is an opening posting, and its value date {Text(posting.ValueDate)} is not its booking date {Text(posting.BookingDate)}.";
        }

        if (posting.Reverses is { } id)
        {
            yield return $"it is an opening posting, and reverses {postings[id]}.";
        }

        foreach (var reversal in reversals)
        {
            yield return $"it is an opening posting, and {reversal} reverses it.";
        }

        var accounts = posting.Lines.Select(line => line.AccountId).OfType<long>().Distinct().Count();
        if (accounts > 1)
        {
            yield return $"it is an opening posting, and names {accounts} accounts.";
        }

        if (!OfAnOpeningPosting().IsMatch(posting.Reference))
        {
            yield return "its reference is not one of an opening posting.";
        }
    }

    /// <summary>The batch number as six digits, and the account id or the GL account number.</summary>
    [GeneratedRegex("^OPN-(?!000000)[0-9]{6}-(A-[1-9][0-9]{0,15}|G-[A-Z0-9-]{1,20})\\z", RegexOptions.CultureInvariant)]
    private static partial Regex OfAnOpeningPosting();

    /// <summary>The batch number as six digits, and the lowest account id of the page.</summary>
    [GeneratedRegex("^OPN-(?!000000)[0-9]{6}-I-[1-9][0-9]{0,15}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex OfAPageOfInterest();

    /// <summary>The GL accounts that were opened before their currency was kept.</summary>
    private static async Task<List<string>> OfTheChart(SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = new SqlCommand(
            "SELECT account.GlAccountNumber, account.OpenedOn, kept.Currency, kept.KeptOn FROM core.GlAccount AS account " +
            "INNER JOIN core.LedgerCurrency AS kept ON kept.Currency = account.Currency WHERE account.OpenedOn < kept.KeptOn ORDER BY account.GlAccountId",
            connection,
            transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var problems = new List<string>();
        while (await reader.ReadAsync())
        {
            var (openedOn, keptOn) = (await reader.GetFieldValueAsync<DateOnly>(1), await reader.GetFieldValueAsync<DateOnly>(3));
            problems.Add($"the GL account {reader.GetString(0)}: it was opened on {Text(openedOn)}, and {reader.GetString(2)} is kept since {Text(keptOn)}.");
        }

        return problems;
    }

    private static decimal Sum(IEnumerable<Line> lines, string side) => lines.Where(line => line.Side == side).Sum(line => line.Amount);

    private static async Task<SortedSet<DateOnly>> Dates(SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = new SqlCommand("SELECT DISTINCT BusinessDate FROM core.BusinessDateChange", connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var dates = new SortedSet<DateOnly>();
        while (await reader.ReadAsync())
        {
            dates.Add(await reader.GetFieldValueAsync<DateOnly>(0));
        }

        return dates;
    }

    private static async Task<Dictionary<long, Posting>> Postings(SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = new SqlCommand(
            "SELECT PostingId, PostingReference, PostingKind, BookingDate, ValueDate, ReversesPostingId FROM core.Posting ORDER BY PostingId", connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var postings = new Dictionary<long, Posting>();
        while (await reader.ReadAsync())
        {
            var id = reader.GetInt64(0);
            postings.Add(id, new Posting(
                id,
                reader.GetString(1),
                reader.GetString(2),
                await reader.GetFieldValueAsync<DateOnly>(3),
                await reader.GetFieldValueAsync<DateOnly>(4),
                await reader.IsDBNullAsync(5) ? null : reader.GetInt64(5),
                []));
        }

        return postings;
    }

    private static async Task<List<Line>> Lines(SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = new SqlCommand(
            "SELECT line.PostingId, line.Place, line.GlAccountId, line.Side, line.Amount, line.Currency, line.AccountId, account.Currency, account.HasSubledger, account.GlAccountNumber, account.OpenedOn " +
            "FROM core.PostingLine AS line INNER JOIN core.GlAccount AS account ON account.GlAccountId = line.GlAccountId ORDER BY line.PostingId, line.Place",
            connection,
            transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new List<Line>();
        while (await reader.ReadAsync())
        {
            lines.Add(new Line(
                reader.GetInt64(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetString(3),
                reader.GetDecimal(4),
                reader.GetString(5),
                await reader.IsDBNullAsync(6) ? null : reader.GetInt64(6),
                reader.GetString(7),
                reader.GetBoolean(8),
                reader.GetString(9),
                await reader.GetFieldValueAsync<DateOnly>(10)));
        }

        return lines;
    }

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private sealed record Posting(long Id, string Reference, string Kind, DateOnly BookingDate, DateOnly ValueDate, long? Reverses, List<Line> Lines)
    {
        public override string ToString() => FormattableString.Invariant($"the posting {Id} ({Reference})");
    }

    private sealed record Line(
        long PostingId,
        int Place,
        int GlAccountId,
        string Side,
        decimal Amount,
        string Currency,
        long? AccountId,
        string GlAccountCurrency,
        bool GlAccountHasSubledger,
        string GlAccountNumber,
        DateOnly GlAccountOpenedOn)
    {
        /// <summary>What a reversal takes over, with the sides exchanged. A line number is the line's own.</summary>
        public (int Place, int GlAccountId, string Side, decimal Amount, string Currency, long? AccountId) Content => (Place, GlAccountId, Side, Amount, Currency, AccountId);

        public (int Place, int GlAccountId, string Side, decimal Amount, string Currency, long? AccountId) Exchanged =>
            Content with { Side = Side == "debit" ? "credit" : "debit" };
    }
}
