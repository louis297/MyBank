using System.Data;
using Microsoft.Data.SqlClient;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// The check of interest (PE2 R37, ADR 0009 point 43), written once. A test that closes a business date, asks for an interest payment or closes an account
/// runs it on its database after its own assertions, beside the check of the history (<see cref="BusinessDateHistory"/>), that of the ledger
/// (<see cref="LedgerBooks"/>), that of the subledger (<see cref="SubledgerBooks"/>), that of the products (<see cref="ProductBooks"/>) and that of the runs
/// (<see cref="EodRuns"/>).
/// </summary>
public static class InterestBooks
{
    /// <summary>
    /// What is wrong with the interest that the database does not refuse, each as one line that names an account, a posting, a product or a GL account, or
    /// nothing. Only an account whose product names its GL accounts of interest has accruals, each of a date on which it was open and that is not to come, worked
    /// out from what its lines up to that date add up to; and it has one for each date whose accrual step ended. Its interest row says the date of its last
    /// accrual and, unless it is closed, the sum of its accruals since its last interest payment. An interest payment is of the accruals before it, rounded, and
    /// has its own posting. No other posting is of the kind <c>interest</c>, and one of the kind <c>accrual</c> has lines against GL accounts of interest alone.
    /// Each interest payable holds the rounded accrued interest of the accounts whose products name it, and is a liability, as each interest expense is an expense.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks. It rounds by Primitives.</remarks>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot);
        Task<List<T>> Rows<T>(string query, Func<SqlDataReader, T> read) => Read(query, read, connection, transaction);

        var businessDate = (await Rows("SELECT MAX(BusinessDate) FROM core.BusinessDateChange", row => row.IsDBNull(0) ? DateOnly.MinValue : Date(row, 0))).Single();
        var products = await Rows(
            "SELECT product.ProductCode, expense.GlAccountNumber, expense.GlAccountType, payable.GlAccountNumber, payable.GlAccountType FROM core.Product AS product " +
            "INNER JOIN core.GlAccount AS expense ON expense.GlAccountNumber = product.InterestExpenseGlAccountNumber " +
            "INNER JOIN core.GlAccount AS payable ON payable.GlAccountNumber = product.InterestPayableGlAccountNumber WHERE product.PaysInterest = 1 ORDER BY product.ProductCode",
            row => new Product(row.GetString(0), new GlAccount(row.GetString(1), row.GetString(2)), new GlAccount(row.GetString(3), row.GetString(4))));
        var accounts = await Rows(
            "SELECT account.AccountId, account.AccountNumber, account.Currency, account.ProductCode, account.OpenedOn, " +
            "(SELECT MAX(change.ChangedOn) FROM core.AccountStateChange AS change WHERE change.AccountId = account.AccountId AND change.ToState = N'closed') " +
            "FROM core.Account AS account ORDER BY account.AccountId",
            row => new Account(row.GetInt64(0), row.GetString(1), Currency.FromCode(row.GetString(2)), row.IsDBNull(3) ? null : row.GetString(3), Date(row, 4), row.IsDBNull(5) ? null : Date(row, 5)));
        var accruals = (await Rows(
            "SELECT AccountId, BusinessDate, Amount, Balance FROM core.Accrual ORDER BY AccountId, BusinessDate",
            row => new Accrual(row.GetInt64(0), Date(row, 1), row.GetDecimal(2), row.GetDecimal(3)))).ToLookup(accrual => accrual.AccountId);
        var interestRows = (await Rows(
            "SELECT AccountId, Amount, AccruedThrough FROM core.AccruedInterest", row => new InterestRow(row.GetInt64(0), row.GetDecimal(1), Date(row, 2)))).ToDictionary(row => row.AccountId);
        var payments = (await Rows(
            "SELECT AccountId, BusinessDate, AccruedInterest, Amount, PostingId, PaidBy FROM core.InterestPayment ORDER BY AccountId, BusinessDate",
            row => new Payment(row.GetInt64(0), Date(row, 1), row.GetDecimal(2), row.GetDecimal(3), row.GetInt64(4), row.GetString(5)))).ToLookup(payment => payment.AccountId);
        var accrued = await Rows(
            "SELECT begun.BusinessDate FROM core.EodStepBegun AS begun INNER JOIN core.EodStepEnded AS ended ON ended.EodStepId = begun.EodStepId " +
            "WHERE begun.Step = N'accrueInterest' ORDER BY begun.BusinessDate",
            row => Date(row, 0));

        const string Lines =
            "FROM core.PostingLine AS line INNER JOIN core.GlAccount AS its ON its.GlAccountId = line.GlAccountId INNER JOIN core.Posting AS posting ON posting.PostingId = line.PostingId ";
        var movements = (await Rows(
            "SELECT line.AccountId, posting.BookingDate, posting.ValueDate, IIF(line.Side = N'credit', line.Amount, -line.Amount) " + Lines + "WHERE line.AccountId IS NOT NULL",
            row => (AccountId: row.GetInt64(0), Its: new Movement(Date(row, 1), Date(row, 2), row.GetDecimal(3))))).ToLookup(row => row.AccountId, row => row.Its);

        // The postings of the two kinds of interest, and whatever an interest payment says is its posting.
        const string OfInterest = "(posting.PostingKind IN (N'accrual', N'interest') OR posting.PostingId IN (SELECT PostingId FROM core.InterestPayment)) ";
        var lines = (await Rows(
            "SELECT line.PostingId, line.Side, its.GlAccountNumber, line.AccountId, line.Amount " + Lines + "WHERE " + OfInterest + "ORDER BY line.PostingId, line.Place",
            row => (PostingId: row.GetInt64(0), Its: new Line(row.GetString(1), row.GetString(2), row.IsDBNull(3) ? null : row.GetInt64(3), row.GetDecimal(4))))).ToLookup(row => row.PostingId, row => row.Its);
        var postings = await Rows(
            "SELECT posting.PostingId, posting.PostingReference, posting.PostingKind, posting.BookingDate, posting.ValueDate, posting.AskedBy FROM core.Posting AS posting WHERE " +
            OfInterest + "ORDER BY posting.PostingId",
            row => new Posting(row.GetInt64(0), row.GetString(1), row.GetString(2), Date(row, 3), Date(row, 4), row.GetString(5), [.. lines[row.GetInt64(0)]]));
        var held = (await Rows(
            "SELECT its.GlAccountNumber, SUM(IIF(line.Side = N'credit', line.Amount, -line.Amount)) " + Lines + "GROUP BY its.GlAccountNumber",
            row => (Number: row.GetString(0), Sum: row.GetDecimal(1)))).ToDictionary(row => row.Number, row => row.Sum);

        var productOf = products.ToDictionary(product => product.Code, StringComparer.Ordinal);
        var postingOf = postings.ToDictionary(posting => posting.Id);
        return
        [
            .. products.SelectMany(OfAProduct),
            .. accounts.SelectMany(account => OfAnAccount(
                new Interest(
                    account,
                    account.ProductCode is { } code ? productOf.GetValueOrDefault(code) : null,
                    [.. accruals[account.Id]],
                    interestRows.GetValueOrDefault(account.Id),
                    [.. payments[account.Id]],
                    [.. movements[account.Id]]),
                businessDate,
                accrued,
                postingOf).Select(problem => $"the account {account.Number}: {problem}")),
            .. OfThePostings(postings, products, payments.SelectMany(its => its).Select(payment => payment.PostingId).ToHashSet()),
            .. products.GroupBy(product => product.Payable.Number, StringComparer.Ordinal).SelectMany(its => OfAnInterestPayable(
                its.Key, held.GetValueOrDefault(its.Key), its.Select(product => product.Code).ToHashSet(StringComparer.Ordinal), accounts, interestRows)),
        ];
    }

    private static IEnumerable<string> OfAProduct(Product product)
    {
        foreach (var (glAccount, what, type) in new[] { (product.Expense, "expense", "expense"), (product.Payable, "payable", "liability") })
        {
            if (glAccount.Type != type)
            {
                yield return $"the product {product.Code}: the GL account {glAccount.Number} of its interest {what} is of the type {glAccount.Type}.";
            }
        }
    }

    /// <param name="its">The account, with everything of its interest.</param>
    /// <param name="businessDate">The business date.</param>
    /// <param name="accrued">The dates whose accrual step ended.</param>
    /// <param name="postings">The postings of interest, by id.</param>
    private static IEnumerable<string> OfAnAccount(Interest its, DateOnly businessDate, IReadOnlyList<DateOnly> accrued, Dictionary<long, Posting> postings)
    {
        var (account, product, accruals, row, payments, _) = its;
        if (accruals.Count > 0 && product is null)
        {
            yield return "it has accruals, and no product that names the GL accounts of its interest.";
        }

        foreach (var problem in accruals.SelectMany(accrual => OfAnAccrual(accrual, its, businessDate)))
        {
            yield return problem;
        }

        var dates = accruals.Select(accrual => accrual.Date).ToHashSet();
        foreach (var date in accrued.Where(date => product is not null && account.OpenedOn <= date && !(account.ClosedOn <= date) && !dates.Contains(date)))
        {
            yield return Invariant($"it has no accrual of {date:yyyy-MM-dd}, whose accrual step ended.");
        }

        if (row is null)
        {
            if (accruals.Count > 0)
            {
                yield return "it has accruals, and no interest row.";
            }
        }
        else
        {
            if (accruals.Count == 0 || accruals[^1].Date != row.Through)
            {
                var last = accruals.Count == 0 ? "it has no accrual" : Invariant($"its last accrual is of {accruals[^1].Date:yyyy-MM-dd}");
                yield return Invariant($"its interest row says {row.Through:yyyy-MM-dd}, and {last}.");
            }

            var since = Sum(accruals, payments.Count == 0 ? DateOnly.MinValue : payments[^1].Date, DateOnly.MaxValue);
            if (account.ClosedOn is null && row.Amount != since)
            {
                yield return Invariant($"its accrued interest is {row.Amount:0.########}, and its accruals since its last interest payment add up to {since:0.########}.");
            }
        }

        var from = DateOnly.MinValue;
        foreach (var payment in payments)
        {
            foreach (var problem in OfAPayment(payment, its, Sum(accruals, from, payment.Date), postings))
            {
                yield return Invariant($"its interest payment of {payment.Date:yyyy-MM-dd} {problem}");
            }

            from = payment.Date;
        }
    }

    private static IEnumerable<string> OfAnAccrual(Accrual accrual, Interest its, DateOnly businessDate)
    {
        var account = its.Account;
        if (accrual.Date < account.OpenedOn)
        {
            yield return Invariant($"it has an accrual of {accrual.Date:yyyy-MM-dd}, and was opened on {account.OpenedOn:yyyy-MM-dd}.");
        }

        if (accrual.Date >= account.ClosedOn)
        {
            yield return Invariant($"it has an accrual of {accrual.Date:yyyy-MM-dd}, and was closed on {account.ClosedOn:yyyy-MM-dd}.");
        }

        if (accrual.Date > businessDate)
        {
            yield return Invariant($"it has an accrual of {accrual.Date:yyyy-MM-dd}, and the business date is {businessDate:yyyy-MM-dd}.");
        }

        var sum = its.Movements.Where(movement => movement.BookingDate <= accrual.Date && movement.ValueDate <= accrual.Date).Sum(movement => movement.Raises);
        if (accrual.Balance != sum)
        {
            yield return Invariant($"its accrual of {accrual.Date:yyyy-MM-dd} was worked out from {accrual.Balance:0.####}, and its lines up to that date add up to {sum:0.####}.");
        }
    }

    /// <param name="payment">The interest payment.</param>
    /// <param name="its">Its account.</param>
    /// <param name="before">The sum of the accruals from the interest payment before it to the day before it.</param>
    /// <param name="postings">The postings of interest, by id.</param>
    private static IEnumerable<string> OfAPayment(Payment payment, Interest its, decimal before, Dictionary<long, Posting> postings)
    {
        var rounded = Rounded(payment.Accrued, its.Account.Currency);
        if (payment.Amount != rounded)
        {
            yield return Invariant($"is of {payment.Amount:0.####}, and the accrued interest {payment.Accrued:0.########} that it paid rounds to {rounded:0.####}.");
        }

        if (payment.Accrued != before)
        {
            yield return Invariant($"paid the accrued interest {payment.Accrued:0.########}, and the accruals before it add up to {before:0.########}.");
        }

        var posting = postings[payment.PostingId];
        var isIts = posting.Kind == "interest" && posting.BookingDate == payment.Date && posting.ValueDate == payment.Date && posting.AskedBy == payment.PaidBy
            && posting.Lines is [{ Side: "debit", AccountId: null } debit, { Side: "credit" } credit]
            && debit.GlAccount == its.Product?.Payable.Number && credit.AccountId == payment.AccountId && debit.Amount == payment.Amount && credit.Amount == payment.Amount;
        if (!isIts)
        {
            yield return Invariant($"has a posting that is not that of an interest payment of {payment.Amount:0.####}.");
        }
    }

    /// <param name="postings">The postings of the two kinds of interest.</param>
    /// <param name="products">The products that name GL accounts of interest.</param>
    /// <param name="paid">The ids of the postings of the interest payments.</param>
    private static IEnumerable<string> OfThePostings(IReadOnlyList<Posting> postings, IReadOnlyList<Product> products, HashSet<long> paid)
    {
        foreach (var posting in postings.Where(posting => posting.Kind == "interest" && !paid.Contains(posting.Id)))
        {
            yield return $"{posting.Called}: it is of the kind interest, and belongs to no interest payment.";
        }

        var ofInterest = products.SelectMany(product => new[] { product.Expense.Number, product.Payable.Number }).ToHashSet(StringComparer.Ordinal);
        foreach (var posting in postings.Where(posting => posting.Kind == "accrual"))
        {
            if (posting.Lines.Any(line => line.AccountId is not null))
            {
                yield return $"{posting.Called}: it is of the kind accrual, and names an account.";
            }

            foreach (var line in posting.Lines.Where(line => line.AccountId is null && !ofInterest.Contains(line.GlAccount)))
            {
                yield return $"{posting.Called}: it is of the kind accrual, and has a line against the GL account {line.GlAccount}, which no product names for its interest.";
            }
        }
    }

    /// <param name="number">The number of the GL account.</param>
    /// <param name="holds">Its credits less its debits.</param>
    /// <param name="products">The codes of the products that name it.</param>
    /// <param name="accounts">Every account.</param>
    /// <param name="rows">The interest rows, by account.</param>
    private static IEnumerable<string> OfAnInterestPayable(
        string number, decimal holds, HashSet<string> products, IReadOnlyList<Account> accounts, Dictionary<long, InterestRow> rows)
    {
        var sum = accounts.Where(account => account.ProductCode is { } code && products.Contains(code) && rows.ContainsKey(account.Id))
            .Sum(account => Rounded(rows[account.Id].Amount, account.Currency));
        if (holds != sum)
        {
            yield return Invariant($"the GL account {number}: it holds {holds:0.####}, and the accrued interest under it, rounded, adds up to {sum:0.####}.");
        }
    }

    /// <summary>The sum of the accruals from a date on, and before another.</summary>
    private static decimal Sum(IReadOnlyList<Accrual> accruals, DateOnly from, DateOnly before) =>
        accruals.Where(accrual => accrual.Date >= from && accrual.Date < before).Sum(accrual => accrual.Amount);

    private static decimal Rounded(decimal amount, Currency currency) => UnroundedAmount.FromCalculation(amount, currency).Round(RoundingMode.HalfAwayFromZero).Amount;

    private static async Task<List<T>> Read<T>(string query, Func<SqlDataReader, T> read, SqlConnection connection, SqlTransaction transaction)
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

    private static DateOnly Date(SqlDataReader row, int column) => row.GetFieldValue<DateOnly>(column);

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private sealed record GlAccount(string Number, string Type);

    /// <summary>A product that names its GL accounts of interest.</summary>
    private sealed record Product(string Code, GlAccount Expense, GlAccount Payable);

    private sealed record Account(long Id, string Number, Currency Currency, string? ProductCode, DateOnly OpenedOn, DateOnly? ClosedOn);

    private sealed record Accrual(long AccountId, DateOnly Date, decimal Amount, decimal Balance);

    private sealed record InterestRow(long AccountId, decimal Amount, DateOnly Through);

    private sealed record Payment(long AccountId, DateOnly Date, decimal Accrued, decimal Amount, long PostingId, string PaidBy);

    /// <summary>A line that names an account, as what it raises the balance by.</summary>
    private sealed record Movement(DateOnly BookingDate, DateOnly ValueDate, decimal Raises);

    private sealed record Line(string Side, string GlAccount, long? AccountId, decimal Amount);

    private sealed record Posting(long Id, string Reference, string Kind, DateOnly BookingDate, DateOnly ValueDate, string AskedBy, IReadOnlyList<Line> Lines)
    {
        public string Called => Invariant($"the posting {Reference} of {BookingDate:yyyy-MM-dd}");
    }

    /// <summary>An account with everything of its interest: its product when that names the GL accounts, and its accruals and interest payments in the order of their dates.</summary>
    private sealed record Interest(
        Account Account, Product? Product, IReadOnlyList<Accrual> Accruals, InterestRow? Row, IReadOnlyList<Payment> Payments, IReadOnlyList<Movement> Movements);
}
