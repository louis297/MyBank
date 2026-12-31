using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using MyBank.Core.Accounts.Domain;

namespace MyBank.Testing;

/// <summary>
/// The check of the subledger (CL7 R24, CL4 R16, CL5 R25, PE5 R21, MG3 R34, ADR 0008 points 40 and 50), written once. A test that changes anything of an account
/// runs it on its database after its own assertions, beside the check of the ledger (<see cref="LedgerBooks"/>) and that of the history (<see cref="BusinessDateHistory"/>). Only a
/// test of the engine that gives a line an account of its own making leaves it out.
/// </summary>
public static class SubledgerBooks
{
    /// <summary>The name of the dormancy step (PE5 R11).</summary>
    private const string DormancyStep = "makeDormant";

    private const string NumberOfTheCore = "it was taken on, and its number is one that the core issues.";

    /// <summary>
    /// What is wrong with the balance rows and with the lines that name an account, each as one line that names the account or the GL
    /// account, or nothing. Each account has a balance row; each line that names an account names one that is there, against the GL
    /// account that it stands under, and counts from no day before it was opened; the line numbers of an account run from 1 with no gap, and its last line number is their number; its
    /// kept balance is the credits less the debits of its lines; and the kept balances of the accounts under a GL account add up to its
    /// balance. The balance row of an account says what its records say: its amount on hold is the sum of its holds in place, the account
    /// freeze that it names is the one in place, and its state is where its changes of state went, each from where the one before it ended.
    /// Nothing is released or lifted before it was placed, and no line that names a closed account was booked after its closing.
    /// The date since which an account is unused is the latest of its opening, its last movement that is no reversal and its last change to open. A
    /// change of state of EOD's is one from open to dormant of an account that was due, with the date and the period that say so. And no account is
    /// open that was due on a date for which the dormancy step ended.
    /// An account that was taken on is unused since the day that it brought, in the place of its opening. A customer and an account that were taken on have numbers
    /// that the core does not issue. An opening posting credits an account that was taken on, as its first line, on its opening date and under the reference of its
    /// batch and its id. And a hold or an account freeze under a request id of a taking on is of such an account, placed on its opening date, where the holds add up
    /// to no more than the opening posting.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks.</remarks>
    /// <param name="database">The test database.</param>
    /// <param name="rule">The account number rule of the test, which says whose serials the core issues. None is New Zealand's as the hosts compose it.</param>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database, IAccountNumberRule? rule = null)
    {
        rule ??= NewZealandAccountNumberRule.OfTheNewCore;
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot);

        var accounts = await Rows(
            "SELECT account.AccountId, account.AccountNumber, account.GlAccountNumber, account.OpenedOn, balance.KeptBalance, balance.LastLineNumber, " +
            "balance.AmountOnHold, balance.AccountState, balance.AccountFreezeId, balance.UnusedSince, account.ProductCode, product.DormancyPeriodDays, " +
            "takenOn.BatchNumber, takenOn.UnusedSince " +
            "FROM core.Account AS account LEFT JOIN core.AccountBalance AS balance ON balance.AccountId = account.AccountId " +
            "LEFT JOIN core.AccountTakenOn AS takenOn ON takenOn.AccountId = account.AccountId " +
            "LEFT JOIN core.Product AS product ON product.ProductCode = account.ProductCode ORDER BY account.AccountId",
            row => new Account(
                row.GetInt64(0),
                row.GetString(1),
                row.GetString(2),
                row.GetFieldValue<DateOnly>(3),
                row.IsDBNull(4)
                    ? null
                    : new Balance(row.GetDecimal(4), row.GetInt64(5), row.GetDecimal(6), row.GetString(7), row.IsDBNull(8) ? null : row.GetInt64(8), row.GetFieldValue<DateOnly>(9)),
                !row.IsDBNull(10),
                row.IsDBNull(11) ? null : row.GetInt32(11),
                row.IsDBNull(12) ? null : new TakenOn(row.GetInt32(12), row.GetFieldValue<DateOnly>(13))),
            connection,
            transaction);
        var lines = (await Rows(
            "SELECT line.AccountId, line.LineNumber, its.GlAccountNumber, IIF(line.Side = N'credit', line.Amount, -line.Amount), posting.ValueDate, posting.BookingDate, " +
            "IIF(posting.PostingKind = N'movement' AND posting.ReversesPostingId IS NULL, 1, 0), IIF(posting.PostingKind = N'opening', posting.PostingReference, NULL) " +
            "FROM core.PostingLine AS line INNER JOIN core.GlAccount AS its ON its.GlAccountId = line.GlAccountId " +
            "INNER JOIN core.Posting AS posting ON posting.PostingId = line.PostingId WHERE line.AccountId IS NOT NULL ORDER BY line.LineNumber",
            row => new Line(
                row.GetInt64(0), row.GetInt64(1), row.GetString(2), row.GetDecimal(3), row.GetFieldValue<DateOnly>(4), row.GetFieldValue<DateOnly>(5), row.GetInt32(6) == 1,
                row.IsDBNull(7) ? null : row.GetString(7)),
            connection,
            transaction)).ToLookup(line => line.AccountId);

        var holds = (await Rows(
            "SELECT hold.AccountId, hold.HoldId, hold.Amount, hold.PlacedOn, release.ReleasedOn, hold.RequestId " +
            "FROM core.Hold AS hold LEFT JOIN core.HoldRelease AS release ON release.HoldId = hold.HoldId ORDER BY hold.HoldId",
            row => (AccountId: row.GetInt64(0), Its: new Placed(row.GetInt64(1), row.GetDecimal(2), row.GetFieldValue<DateOnly>(3), row.IsDBNull(4) ? null : row.GetFieldValue<DateOnly>(4), row.GetString(5))),
            connection,
            transaction)).ToLookup(row => row.AccountId, row => row.Its);
        var freezes = (await Rows(
            "SELECT freeze.AccountId, freeze.AccountFreezeId, freeze.PlacedOn, lift.LiftedOn, freeze.RequestId " +
            "FROM core.AccountFreeze AS freeze LEFT JOIN core.AccountFreezeLift AS lift ON lift.AccountFreezeId = freeze.AccountFreezeId ORDER BY freeze.AccountFreezeId",
            row => (AccountId: row.GetInt64(0), Its: new Placed(row.GetInt64(1), Amount: 0, row.GetFieldValue<DateOnly>(2), row.IsDBNull(3) ? null : row.GetFieldValue<DateOnly>(3), row.GetString(4))),
            connection,
            transaction)).ToLookup(row => row.AccountId, row => row.Its);
        var changes = (await Rows(
            "SELECT AccountId, AccountStateChangeId, FromState, ToState, ChangedOn, Reason, ChangedBy, RequestId FROM core.AccountStateChange ORDER BY AccountStateChangeId",
            row => (
                AccountId: row.GetInt64(0),
                Its: new Change(row.GetInt64(1), row.GetString(2), row.GetString(3), row.GetFieldValue<DateOnly>(4), row.GetString(5), row.GetString(6), row.GetString(7))),
            connection,
            transaction)).ToLookup(row => row.AccountId, row => row.Its);

        // The latest business date for which the dormancy step ended: up to it no account is open that was due.
        var madeDormantUpTo = (await Rows(
            $"SELECT MAX(begun.BusinessDate) FROM core.EodStepBegun AS begun INNER JOIN core.EodStepEnded AS ended ON ended.EodStepId = begun.EodStepId WHERE begun.Step = N'{DormancyStep}'",
            row => row.IsDBNull(0) ? (DateOnly?)null : row.GetFieldValue<DateOnly>(0),
            connection,
            transaction)).Single();

        // The balance is added up from every line against the GL account, also one that would name no account.
        var glAccounts = await Rows(
            "SELECT its.GlAccountNumber, COALESCE(SUM(IIF(line.Side = N'credit', line.Amount, -line.Amount)), 0) " +
            "FROM core.GlAccount AS its LEFT JOIN core.PostingLine AS line ON line.GlAccountId = its.GlAccountId WHERE its.HasSubledger = 1 GROUP BY its.GlAccountNumber",
            row => (Number: row.GetString(0), Balance: row.GetDecimal(1)),
            connection,
            transaction);

        var customers = await Rows("SELECT CustomerNumber FROM core.CustomerTakenOn ORDER BY CustomerNumber", row => CustomerNumber.Of(row.GetString(0)), connection, transaction);
        var problems = customers.Where(number => number.IsInTheRangeOfTheCore).Select(number => $"the customer {number}: {NumberOfTheCore}").ToList();
        problems.AddRange(accounts
            .SelectMany(account => OfAnAccount(account, [.. lines[account.Id]])
                .Concat(OfATakingOn(account, rule, [.. lines[account.Id].Where(line => line.OpeningReference is not null)], [.. holds[account.Id]], [.. freezes[account.Id]]))
                .Concat(OfWhatItIsNow(account.Balance, [.. holds[account.Id]], [.. freezes[account.Id]], [.. changes[account.Id]], lines[account.Id]))
                .Concat(OfItsDormancy(account, [.. changes[account.Id]], [.. lines[account.Id].Where(line => line.IsAUse)], madeDormantUpTo))
                .Select(problem => $"the account {account.Number}: {problem}")));
        var ids = accounts.Select(account => account.Id).ToHashSet();
        problems.AddRange(lines.Where(its => !ids.Contains(its.Key)).Select(its => Invariant($"the account with the id {its.Key}: {its.Count()} lines name it, and there is no such account.")));
        foreach (var (number, balance) in glAccounts)
        {
            var kept = accounts.Where(account => account.GlAccountNumber == number).Sum(account => account.Balance?.Kept ?? 0);
            if (kept != balance)
            {
                problems.Add(Invariant($"the GL account {number}: its balance is {balance:0.####}, and the kept balances under it add up to {kept:0.####}."));
            }
        }

        return problems;
    }

    private static IEnumerable<string> OfAnAccount(Account account, IReadOnlyList<Line> lines)
    {
        foreach (var line in lines.Where(line => line.GlAccountNumber != account.GlAccountNumber))
        {
            yield return Invariant($"its line {line.Number} is against the GL account {line.GlAccountNumber}, and it stands under {account.GlAccountNumber}.");
        }

        foreach (var line in lines.Where(line => line.ValueDate < account.OpenedOn))
        {
            yield return Invariant($"its line {line.Number} counts from {line.ValueDate:yyyy-MM-dd}, and it was opened on {account.OpenedOn:yyyy-MM-dd}.");
        }

        if (!lines.Select(line => line.Number).SequenceEqual(Enumerable.Range(1, lines.Count).Select(number => (long)number)))
        {
            yield return $"its line numbers are {string.Join(", ", lines.Select(line => line.Number))}.";
        }

        if (account.Balance is not { } balance)
        {
            yield return "it has no balance row.";
            yield break;
        }

        if (balance.LastLineNumber != lines.Count)
        {
            yield return Invariant($"its last line number is {balance.LastLineNumber}, and {lines.Count} lines name it.");
        }

        var sum = lines.Sum(line => line.Raises);
        if (balance.Kept != sum)
        {
            yield return Invariant($"its kept balance is {balance.Kept:0.####}, and its lines add up to {sum:0.####}.");
        }
    }

    /// <summary>What is wrong with what an account was taken on with, and with what says so of an account that was not (MG3 R34).</summary>
    /// <param name="account">The account.</param>
    /// <param name="rule">The account number rule.</param>
    /// <param name="openings">Its lines of an opening posting.</param>
    /// <param name="holds">Every hold of it, also one that was released.</param>
    /// <param name="freezes">Every account freeze of it, also one that was lifted.</param>
    private static IEnumerable<string> OfATakingOn(
        Account account, IAccountNumberRule rule, IReadOnlyList<Line> openings, IReadOnlyList<Placed> holds, IReadOnlyList<Placed> freezes)
    {
        if (account.TakenOn is not null && rule.IsOfItsSerials(AccountNumber.Of(account.Number)))
        {
            yield return NumberOfTheCore;
        }

        foreach (var line in openings)
        {
            if (account.TakenOn is not { } takenOn)
            {
                yield return $"its line {line.Number} is of an opening posting, and it was not taken on.";
                continue;
            }

            if (line.Raises <= 0)
            {
                yield return $"its line {line.Number} is of an opening posting, and is a debit.";
            }

            if (line.Number != 1)
            {
                yield return $"its line {line.Number} is of an opening posting, which makes the first line of an account.";
            }

            if (line.BookingDate != account.OpenedOn)
            {
                yield return Invariant($"its line {line.Number} is of an opening posting that was booked on {line.BookingDate:yyyy-MM-dd}, and it was opened on {account.OpenedOn:yyyy-MM-dd}.");
            }

            var reference = Invariant($"OPN-{takenOn.Batch:D6}-A-{account.Id}");
            if (line.OpeningReference != reference)
            {
                yield return $"its line {line.Number} is of the opening posting {line.OpeningReference}, and it was taken on under {reference}.";
            }
        }

        var brought = holds.Where(IsOfATakingOn).ToList();
        foreach (var (what, itsOwn, placed) in brought.Select(its => ("hold", Invariant($"TKO-H-{account.Id}-"), its))
            .Concat(freezes.Where(IsOfATakingOn).Select(its => ("account freeze", Invariant($"TKO-F-{account.Id}"), its))))
        {
            var begins = $"its {what} {placed.Id} has the request id {placed.Request},";
            if (account.TakenOn is null)
            {
                yield return $"{begins} and it was not taken on.";
                continue;
            }

            var isItsOwn = itsOwn.EndsWith('-')
                ? placed.Request.StartsWith(itsOwn, StringComparison.Ordinal) && int.TryParse(placed.Request.AsSpan(itsOwn.Length), NumberStyles.None, CultureInfo.InvariantCulture, out _)
                : placed.Request == itsOwn;
            if (!isItsOwn)
            {
                yield return $"{begins} which is none of its own.";
            }

            if (placed.PlacedOn != account.OpenedOn)
            {
                yield return Invariant($"{begins} and was placed on {placed.PlacedOn:yyyy-MM-dd}, and not on its opening date {account.OpenedOn:yyyy-MM-dd}.");
            }
        }

        var (onHold, opened) = (brought.Sum(hold => hold.Amount), openings.Sum(line => line.Raises));
        if (onHold > opened && brought.Count > 0)
        {
            yield return Invariant($"the holds that it was taken on with add up to {onHold:0.####}, and its opening posting is of {opened:0.####}.");
        }

        static bool IsOfATakingOn(Placed placed) => placed.Request.StartsWith("TKO-", StringComparison.Ordinal);
    }

    /// <summary>What is wrong with its holds, its account freezes and its changes of state, and with what its balance row says of them (CL5 R25).</summary>
    private static IEnumerable<string> OfWhatItIsNow(Balance? row, IReadOnlyList<Placed> holds, IReadOnlyList<Placed> freezes, IReadOnlyList<Change> changes, IEnumerable<Line> lines)
    {
        foreach (var (what, ended, placed) in holds.Select(its => ("hold", "released", its)).Concat(freezes.Select(its => ("account freeze", "lifted", its))))
        {
            if (placed.EndedOn < placed.PlacedOn)
            {
                yield return Invariant($"its {what} {placed.Id} was {ended} on {placed.EndedOn:yyyy-MM-dd}, and placed on {placed.PlacedOn:yyyy-MM-dd}.");
            }
        }

        var state = "open";
        foreach (var change in changes)
        {
            if (change.From != state)
            {
                yield return Invariant($"its change of state {change.Id} begins at {change.From}, and the account was {state}.");
            }

            state = change.To;
        }

        if (changes.FirstOrDefault(change => change.To == "closed") is { } closing)
        {
            foreach (var line in lines.Where(line => line.BookingDate > closing.ChangedOn))
            {
                yield return Invariant($"its line {line.Number} was booked on {line.BookingDate:yyyy-MM-dd}, and it was closed on {closing.ChangedOn:yyyy-MM-dd}.");
            }
        }

        var frozen = freezes.Where(freeze => freeze.EndedOn is null).Select(freeze => freeze.Id).ToList();
        if (frozen.Count > 1)
        {
            yield return $"it has the account freezes {string.Join(" and ", frozen)} in place.";
        }

        if (row is null)
        {
            yield break;
        }

        var onHold = holds.Where(hold => hold.EndedOn is null).Sum(hold => hold.Amount);
        if (row.OnHold != onHold)
        {
            yield return Invariant($"its amount on hold is {row.OnHold:0.####}, and its holds in place add up to {onHold:0.####}.");
        }

        if (row.State != state)
        {
            yield return $"its state is {row.State}, and its changes of state left it {state}.";
        }

        if (row.Freeze is not { } named)
        {
            if (frozen.Count > 0)
            {
                yield return Invariant($"its balance row names no account freeze, and the account freeze {frozen[0]} is in place.");
            }
        }
        else if (!frozen.Contains(named))
        {
            yield return Invariant($"its balance row names the account freeze {named}, which is not in place.");
        }
    }

    /// <summary>What is wrong with the date since which it is unused, with the changes of state that EOD made of it, and with an account that EOD left open (PE5 R21).</summary>
    /// <param name="account">The account.</param>
    /// <param name="changes">Its changes of state, in the order of their ids.</param>
    /// <param name="uses">Its lines of a movement that is no reversal.</param>
    /// <param name="madeDormantUpTo">The latest business date for which the dormancy step ended, or null when it ended for none.</param>
    private static IEnumerable<string> OfItsDormancy(Account account, IReadOnlyList<Change> changes, IReadOnlyList<Line> uses, DateOnly? madeDormantUpTo)
    {
        foreach (var (change, before) in changes.Select((change, at) => (change, changes.Take(at))).Where(its => its.change.By == "eod" || its.change.Request.StartsWith("EOD-", StringComparison.Ordinal)))
        {
            var what = Invariant($"its change of state {change.Id} is EOD's, and");
            var request = Invariant($"EOD-DOR-{change.ChangedOn:yyyy-MM-dd}-{account.Id}");
            if ((change.From, change.To, change.By, change.Request) != ("open", "dormant", "eod", request))
            {
                yield return $"{what} is from {change.From} to {change.To}, asked for by {change.By} under {change.Request}, and not from open to dormant, asked for by eod under {request}.";
                continue;
            }

            if (account.DormancyPeriodDays is not { } period)
            {
                yield return account.HasAProduct ? $"{what} its product sets no dormancy period." : $"{what} it has no product.";
                continue;
            }

            var since = UnusedSince(before, uses.Where(line => line.BookingDate <= change.ChangedOn));
            if (since.AddDays(period) > change.ChangedOn)
            {
                yield return Invariant($"{what} was made on {change.ChangedOn:yyyy-MM-dd}, before its dormancy date {since.AddDays(period):yyyy-MM-dd}.");
            }

            var reason = Invariant($"Unused since {since:yyyy-MM-dd}, for {period} business dates.");
            if (change.Reason != reason)
            {
                yield return $"{what} gives the reason '{change.Reason}' and not '{reason}'.";
            }
        }

        if (account.Balance is not { } row)
        {
            yield break;
        }

        var now = UnusedSince(changes, uses);
        if (row.UnusedSince != now)
        {
            yield return Invariant($"its balance row says that it is unused since {row.UnusedSince:yyyy-MM-dd}, and its records say {now:yyyy-MM-dd}.");
        }

        if (row.State == "open" && account.DormancyPeriodDays is { } days && now.AddDays(days) <= madeDormantUpTo)
        {
            yield return Invariant($"it is open, its dormancy date is {now.AddDays(days):yyyy-MM-dd}, and the dormancy step ended for {madeDormantUpTo:yyyy-MM-dd}.");
        }

        DateOnly UnusedSince(IEnumerable<Change> upTo, IEnumerable<Line> used) =>
            used.Select(line => line.BookingDate).Concat(upTo.Where(change => change.To == "open").Select(change => change.ChangedOn)).Append(account.TakenOn?.UnusedSince ?? account.OpenedOn).Max();
    }

    private static async Task<List<T>> Rows<T>(string query, Func<SqlDataReader, T> read, SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = new SqlCommand(query, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private sealed record Account(long Id, string Number, string GlAccountNumber, DateOnly OpenedOn, Balance? Balance, bool HasAProduct, int? DormancyPeriodDays, TakenOn? TakenOn);

    /// <summary>A take-on record.</summary>
    /// <param name="Batch">The batch number.</param>
    /// <param name="UnusedSince">The day that the account brought.</param>
    private sealed record TakenOn(int Batch, DateOnly UnusedSince);

    /// <param name="Kept">The kept balance.</param>
    /// <param name="LastLineNumber">The last line number.</param>
    /// <param name="OnHold">The amount on hold.</param>
    /// <param name="State">The word for its state.</param>
    /// <param name="Freeze">The id of the account freeze that it names, or null.</param>
    /// <param name="UnusedSince">The date since which the account is unused.</param>
    private sealed record Balance(decimal Kept, long LastLineNumber, decimal OnHold, string State, long? Freeze, DateOnly UnusedSince);

    /// <summary>A hold or an account freeze.</summary>
    /// <param name="Id">Its id.</param>
    /// <param name="Amount">The money of a hold.</param>
    /// <param name="PlacedOn">The business date on which it was placed.</param>
    /// <param name="EndedOn">The business date on which it was released or lifted, or null while it is in place.</param>
    /// <param name="Request">The request id under which it was placed.</param>
    private sealed record Placed(long Id, decimal Amount, DateOnly PlacedOn, DateOnly? EndedOn, string Request);

    private sealed record Change(long Id, string From, string To, DateOnly ChangedOn, string Reason, string By, string Request);

    /// <param name="AccountId">The account that it names.</param>
    /// <param name="Number">Its line number.</param>
    /// <param name="GlAccountNumber">The GL account that it is against.</param>
    /// <param name="Raises">What it raises the balance of the account by: its amount, and below zero for a debit.</param>
    /// <param name="ValueDate">The value date of its posting.</param>
    /// <param name="BookingDate">The booking date of its posting.</param>
    /// <param name="IsAUse">Whether its posting is a movement and no reversal.</param>
    /// <param name="OpeningReference">The posting reference of an opening posting, or null for a line of any other.</param>
    private sealed record Line(
        long AccountId, long Number, string GlAccountNumber, decimal Raises, DateOnly ValueDate, DateOnly BookingDate, bool IsAUse, string? OpeningReference);
}
