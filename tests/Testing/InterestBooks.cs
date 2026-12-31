using System.Data;
using Microsoft.Data.SqlClient;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// The check of interest (PE2 R37, PE6 R31, PE4 R29, MG3 R34, ADR 0009 point 43), written once. A test that closes a business date, asks for an interest payment or closes an account
/// runs it on its database after its own assertions, beside the check of the history (<see cref="BusinessDateHistory"/>), that of the ledger
/// (<see cref="LedgerBooks"/>), that of the subledger (<see cref="SubledgerBooks"/>), that of the products (<see cref="ProductBooks"/>) and that of the runs
/// (<see cref="EodRuns"/>).
/// </summary>
public static class InterestBooks
{
    /// <summary>
    /// What is wrong with the interest that the database does not refuse, each as one line that names an account, a posting, a product or a GL account, or
    /// nothing. Only an account whose product names its GL accounts of interest has accruals, each of a date on which it was open and that is not to come, worked
    /// out from what its lines up to that date add up to, by the rate set that held on it, and of what that balance earns by it in a day (PE2 R15); and it has one
    /// for each date whose accrual step ended. Its interest row says the date of its last accrual and, unless it is closed, the sum of its accruals and of its
    /// interest adjustments since it last started again, at an interest payment or at a write-off. Each of the two is of what had accrued before it, rounded, and
    /// has its own posting. No other posting is of the kind <c>interest</c>, and one of the kind <c>accrual</c> has lines against GL accounts of interest alone.
    /// Each interest payable holds the rounded accrued interest of the accounts whose products name it, and is a liability, as each interest expense is an
    /// expense. An account that earns interest has an interest adjustment for each date whose adjustment step ended and on which a line with an earlier value date
    /// was booked to it. That says the earliest of those value dates, and has a day for each accrual from there to the day before, with the two balances that the
    /// lines give and the rate set of the accrual, and is what its days add up to. What is held of tax is written in <c>TaxBooks</c>.
    /// Of the accounts that were taken on, those whose product names its GL accounts of interest have an opening accrued interest, and no other account has. It
    /// counts in the sums as an accrual of the day as at, and an account with no accrual yet has it as its interest row.
    /// </summary>
    /// <remarks>
    /// It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks. It works out a day's interest by an arithmetic of its own,
    /// rounds by Primitives, and asks the day count for the part of a year and the tax rule for the treatment and the tax.
    /// </remarks>
    /// <param name="database">The test database.</param>
    /// <param name="taxRule">The tax rule of the test. None is that of the hosts (PE4 R29).</param>
    /// <param name="dayCounts">The day counts of the test. None are those of the hosts.</param>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database, ITaxRule? taxRule = null, DayCounts? dayCounts = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot);
        var rows = new RowsOf(connection, transaction);
        Task<List<T>> Rows<T>(string query, Func<SqlDataReader, T> read) => rows.Rows(query, read);

        var businessDate = (await Rows("SELECT MAX(BusinessDate) FROM core.BusinessDateChange", row => row.IsDBNull(0) ? DateOnly.MinValue : Date(row, 0))).Single();
        var tiers = (await Rows(
            "SELECT ProductCode, RateSetNumber, FromAmount, AnnualRate FROM core.RateTier ORDER BY ProductCode, RateSetNumber, Place",
            row => (Of: (row.GetString(0), row.GetInt32(1)), Its: new Tier(row.GetDecimal(2), row.GetDecimal(3))))).ToLookup(row => row.Of, row => row.Its);
        var rateSets = (await Rows(
            "SELECT ProductCode, RateSetNumber, HoldsFrom FROM core.RateSet",
            row => (Code: row.GetString(0), Its: new RateSet(row.GetInt32(1), Date(row, 2), [.. tiers[(row.GetString(0), row.GetInt32(1))]])))).ToLookup(row => row.Code, row => row.Its);
        var products = await Rows(
            "SELECT product.ProductCode, expense.GlAccountNumber, expense.GlAccountType, payable.GlAccountNumber, payable.GlAccountType, product.DayCount FROM core.Product AS product " +
            "INNER JOIN core.GlAccount AS expense ON expense.GlAccountNumber = product.InterestExpenseGlAccountNumber " +
            "INNER JOIN core.GlAccount AS payable ON payable.GlAccountNumber = product.InterestPayableGlAccountNumber WHERE product.PaysInterest = 1 ORDER BY product.ProductCode",
            row => new Product(
                row.GetString(0), new GlAccount(row.GetString(1), row.GetString(2)), new GlAccount(row.GetString(3), row.GetString(4)), DayCountWord.Of(row.GetString(5)),
                [.. rateSets[row.GetString(0)]]));
        var accounts = await Rows(
            "SELECT account.AccountId, account.AccountNumber, account.Currency, account.ProductCode, account.OpenedOn, " +
            "(SELECT MAX(change.ChangedOn) FROM core.AccountStateChange AS change WHERE change.AccountId = account.AccountId AND change.ToState = N'closed') " +
            "FROM core.Account AS account ORDER BY account.AccountId",
            row => new Account(row.GetInt64(0), row.GetString(1), Currency.FromCode(row.GetString(2)), row.IsDBNull(3) ? null : row.GetString(3), Date(row, 4), row.IsDBNull(5) ? null : Date(row, 5)));
        var accruals = (await Rows(
            "SELECT AccountId, BusinessDate, Amount, Balance, RateSetNumber FROM core.Accrual ORDER BY AccountId, BusinessDate",
            row => new Accrual(row.GetInt64(0), Date(row, 1), row.GetDecimal(2), row.GetDecimal(3), row.GetInt32(4)))).ToLookup(accrual => accrual.AccountId);
        var interestRows = (await Rows(
            "SELECT AccountId, Amount, AccruedThrough FROM core.AccruedInterest", row => new InterestRow(row.GetInt64(0), row.GetDecimal(1), Date(row, 2)))).ToDictionary(row => row.AccountId);
        var openings = (await Rows(
            "SELECT AccountId, Amount, AsAt FROM core.OpeningAccruedInterest", row => new Opening(row.GetInt64(0), row.GetDecimal(1), Date(row, 2)))).ToDictionary(row => row.AccountId);
        var takenOn = (await Rows("SELECT AccountId FROM core.AccountTakenOn", row => row.GetInt64(0))).ToHashSet();
        var payments = (await Rows(
            "SELECT AccountId, BusinessDate, AccruedInterest, Amount, PostingId, PaidBy FROM core.InterestPayment ORDER BY AccountId, BusinessDate",
            row => new Payment(row.GetInt64(0), Date(row, 1), row.GetDecimal(2), row.GetDecimal(3), row.GetInt64(4), row.GetString(5)))).ToLookup(payment => payment.AccountId);
        var days = (await Rows(
            "SELECT AccountId, BusinessDate, AccrualDate, BalanceBefore, BalanceAfter, RateSetNumber, Amount FROM core.InterestAdjustmentDay ORDER BY AccountId, BusinessDate, AccrualDate",
            row => (AccountId: row.GetInt64(0), Of: Date(row, 1), Its: new AdjustedDay(Date(row, 2), row.GetDecimal(3), row.GetDecimal(4), row.GetInt32(5), row.GetDecimal(6)))))
            .ToLookup(row => (row.AccountId, row.Of), row => row.Its);
        var adjustments = (await Rows(
            "SELECT AccountId, BusinessDate, Amount, FirstValueDate FROM core.InterestAdjustment ORDER BY AccountId, BusinessDate",
            row => new Adjustment(row.GetInt64(0), Date(row, 1), row.GetDecimal(2), Date(row, 3), [.. days[(row.GetInt64(0), Date(row, 1))]]))).ToLookup(adjustment => adjustment.AccountId);
        var writeOffs = (await Rows(
            "SELECT AccountId, BusinessDate, AccruedInterest, Amount, PostingId, WrittenOffBy FROM core.InterestWriteOff ORDER BY AccountId, BusinessDate",
            row => new WriteOff(row.GetInt64(0), Date(row, 1), row.GetDecimal(2), row.GetDecimal(3), row.GetInt64(4), row.GetString(5)))).ToLookup(writeOff => writeOff.AccountId);
        var ended = (await Rows(
            "SELECT begun.Step, begun.BusinessDate FROM core.EodStepBegun AS begun INNER JOIN core.EodStepEnded AS ended ON ended.EodStepId = begun.EodStepId " +
            "WHERE begun.Step IN (N'accrueInterest', N'adjustInterest') ORDER BY begun.BusinessDate",
            row => (Step: row.GetString(0), Date: Date(row, 1)))).ToLookup(row => row.Step, row => row.Date, StringComparer.Ordinal);

        const string Lines =
            "FROM core.PostingLine AS line INNER JOIN core.GlAccount AS its ON its.GlAccountId = line.GlAccountId INNER JOIN core.Posting AS posting ON posting.PostingId = line.PostingId ";
        var movements = (await Rows(
            "SELECT line.AccountId, posting.BookingDate, posting.ValueDate, IIF(line.Side = N'credit', line.Amount, -line.Amount) " + Lines + "WHERE line.AccountId IS NOT NULL",
            row => (AccountId: row.GetInt64(0), Its: new Movement(Date(row, 1), Date(row, 2), row.GetDecimal(3))))).ToLookup(row => row.AccountId, row => row.Its);

        // The postings of the two kinds of interest, and whatever an interest payment or a write-off says is its posting.
        const string OfInterest =
            "(posting.PostingKind IN (N'accrual', N'interest') OR posting.PostingId IN (SELECT PostingId FROM core.InterestPayment UNION ALL SELECT PostingId FROM core.InterestWriteOff)) ";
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
                    takenOn.Contains(account.Id),
                    openings.GetValueOrDefault(account.Id),
                    interestRows.GetValueOrDefault(account.Id),
                    [.. payments[account.Id]],
                    [.. adjustments[account.Id]],
                    [.. writeOffs[account.Id]],
                    [.. movements[account.Id]]),
                businessDate,
                ended,
                postingOf,
                dayCounts ?? DayCounts.OfTheNewCore).Select(problem => $"the account {account.Number}: {problem}")),
            .. OfThePostings(postings, products, payments.SelectMany(its => its).Select(payment => payment.PostingId).ToHashSet()),
            .. products.GroupBy(product => product.Payable.Number, StringComparer.Ordinal).SelectMany(its => OfAnInterestPayable(
                its.Key, held.GetValueOrDefault(its.Key), its.Select(product => product.Code).ToHashSet(StringComparer.Ordinal), accounts, interestRows)),
            .. await TaxBooks.Problems(rows, businessDate, taxRule ?? new NewZealandTaxRule()),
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
    /// <param name="ended">The dates whose accrual step ended, and those whose adjustment step ended, by the name of the step.</param>
    /// <param name="postings">The postings of interest, by id.</param>
    /// <param name="dayCounts">The day counts of the core.</param>
    private static IEnumerable<string> OfAnAccount(Interest its, DateOnly businessDate, ILookup<string, DateOnly> ended, Dictionary<long, Posting> postings, DayCounts dayCounts)
    {
        var (account, product, accruals, takenOn, opening, row, payments, _, writeOffs, _) = its;
        if (accruals.Count > 0 && product is null)
        {
            yield return "it has accruals, and no product that names the GL accounts of its interest.";
        }

        if (opening is not null && product is null)
        {
            yield return "it has an opening accrued interest, and no product that names the GL accounts of its interest.";
        }

        if (opening is null && takenOn && product is not null)
        {
            yield return "it was taken on under a product that pays interest, and has no opening accrued interest.";
        }

        foreach (var problem in accruals.SelectMany(accrual => OfAnAccrual(accrual, its, businessDate).Concat(product is null ? [] : OfItsAmount(accrual, account, product, dayCounts))))
        {
            yield return problem;
        }

        var dates = accruals.Select(accrual => accrual.Date).ToHashSet();
        foreach (var date in ended["accrueInterest"].Where(date => product is not null && account.OpenedOn <= date && !(account.ClosedOn <= date) && !dates.Contains(date)))
        {
            yield return Invariant($"it has no accrual of {date:yyyy-MM-dd}, whose accrual step ended.");
        }

        if (row is null)
        {
            if (accruals.Count > 0)
            {
                yield return "it has accruals, and no interest row.";
            }
            else if (opening is not null)
            {
                yield return "it has an opening accrued interest, and no interest row.";
            }
        }
        else
        {
            if ((accruals.Count > 0 ? accruals[^1].Date : opening?.AsAt) != row.Through)
            {
                var last = accruals.Count > 0 ? Invariant($"its last accrual is of {accruals[^1].Date:yyyy-MM-dd}")
                    : opening is null ? "it has no accrual" : Invariant($"its opening accrued interest is as at {opening.AsAt:yyyy-MM-dd}");
                yield return Invariant($"its interest row says {row.Through:yyyy-MM-dd}, and {last}.");
            }

            var since = its.AccruedBefore(DateOnly.MaxValue);
            if (account.ClosedOn is null && row.Amount != since)
            {
                yield return Invariant(
                    $"its accrued interest is {row.Amount:0.########}, and its accruals and interest adjustments since it last started again add up to {since:0.########}.");
            }
        }

        foreach (var payment in payments)
        {
            foreach (var problem in OfAPayment(payment, its, its.AccruedBefore(payment.Date), postings))
            {
                yield return Invariant($"its interest payment of {payment.Date:yyyy-MM-dd} {problem}");
            }
        }

        foreach (var problem in OfTheAdjustments(its, businessDate, ended["adjustInterest"]))
        {
            yield return problem;
        }

        foreach (var writeOff in writeOffs)
        {
            foreach (var problem in OfAWriteOff(writeOff, its, its.AccruedBefore(writeOff.Date), postings))
            {
                yield return Invariant($"its interest write-off of {writeOff.Date:yyyy-MM-dd} {problem}");
            }

            if (payments.Any(payment => payment.Date == writeOff.Date))
            {
                yield return Invariant($"it has an interest payment and an interest write-off of {writeOff.Date:yyyy-MM-dd}.");
            }
        }
    }

    /// <param name="its">The account, with everything of its interest.</param>
    /// <param name="businessDate">The business date.</param>
    /// <param name="adjusted">The dates whose adjustment step ended.</param>
    private static IEnumerable<string> OfTheAdjustments(Interest its, DateOnly businessDate, IEnumerable<DateOnly> adjusted)
    {
        var (account, product, adjustments) = (its.Account, its.Product, its.Adjustments);
        if (adjustments.Count > 0 && product is null)
        {
            yield return "it has interest adjustments, and no product that names the GL accounts of its interest.";
        }

        // The earliest value date of the lines that were booked on a date with an earlier one, by that date.
        var backDated = its.Movements.Where(movement => movement.ValueDate < movement.BookingDate)
            .GroupBy(movement => movement.BookingDate, movement => movement.ValueDate).ToDictionary(of => of.Key, of => of.Min());
        foreach (var problem in adjustments.SelectMany(adjustment => OfAnAdjustment(adjustment, its, businessDate, backDated)))
        {
            yield return problem;
        }

        var dates = adjustments.Select(adjustment => adjustment.Date).ToHashSet();
        foreach (var date in adjusted.Where(date => product is not null && backDated.ContainsKey(date) && !dates.Contains(date)))
        {
            yield return Invariant($"it has no interest adjustment of {date:yyyy-MM-dd}, whose adjustment step ended, and on which a line with an earlier value date was booked to it.");
        }

        foreach (var date in backDated.Keys.Where(date => date >= account.ClosedOn).Order())
        {
            yield return Invariant($"a line with an earlier value date was booked to it on {date:yyyy-MM-dd}, and it was closed on {account.ClosedOn:yyyy-MM-dd}.");
        }
    }

    /// <param name="adjustment">The interest adjustment.</param>
    /// <param name="its">Its account.</param>
    /// <param name="businessDate">The business date.</param>
    /// <param name="backDated">For each date on which a line with an earlier value date was booked to the account, the earliest of those value dates.</param>
    private static IEnumerable<string> OfAnAdjustment(Adjustment adjustment, Interest its, DateOnly businessDate, Dictionary<DateOnly, DateOnly> backDated)
    {
        var called = Invariant($"its interest adjustment of {adjustment.Date:yyyy-MM-dd}");
        if (adjustment.Date > businessDate)
        {
            yield return Invariant($"{called} is of a date to come: the business date is {businessDate:yyyy-MM-dd}.");
        }

        if (adjustment.Date >= its.Account.ClosedOn)
        {
            yield return Invariant($"{called} is of no day of the account, which was closed on {its.Account.ClosedOn:yyyy-MM-dd}.");
        }

        if (!backDated.TryGetValue(adjustment.Date, out var first))
        {
            yield return Invariant($"{called} says the first value date {adjustment.FirstValueDate:yyyy-MM-dd}, and no line of that date has an earlier value date.");
        }
        else if (adjustment.FirstValueDate != first)
        {
            yield return Invariant($"{called} says the first value date {adjustment.FirstValueDate:yyyy-MM-dd}, and that of its lines is {first:yyyy-MM-dd}.");
        }

        var sum = adjustment.Days.Sum(day => day.Amount);
        if (adjustment.Amount != sum)
        {
            yield return Invariant($"{called} is of {adjustment.Amount:0.########}, and its days add up to {sum:0.########}.");
        }

        var days = adjustment.Days.Select(day => day.Date).ToHashSet();
        foreach (var accrual in its.Accruals.Where(accrual => accrual.Date >= adjustment.FirstValueDate && accrual.Date < adjustment.Date && !days.Contains(accrual.Date)))
        {
            yield return Invariant($"{called} has no day of {accrual.Date:yyyy-MM-dd}, of which there is an accrual.");
        }

        foreach (var day in adjustment.Days)
        {
            foreach (var (what, balance, bookedBefore) in new[] { ("was", day.Before, adjustment.Date), ("is", day.After, adjustment.Date.AddDays(1)) })
            {
                var of = its.Movements.Where(movement => movement.ValueDate <= day.Date && movement.BookingDate < bookedBefore).Sum(movement => movement.Raises);
                if (balance != of)
                {
                    yield return Invariant($"{called} says of {day.Date:yyyy-MM-dd} that the balance as it {what} is {balance:0.####}, and the lines add up to {of:0.####}.");
                }
            }

            // That the account has an accrual of the day is for the foreign key to keep.
            var rateSet = its.Accruals.Single(accrual => accrual.Date == day.Date).RateSet;
            if (day.RateSet != rateSet)
            {
                yield return Invariant($"{called} is by the rate set {day.RateSet} for {day.Date:yyyy-MM-dd}, and the accrual of that day by the rate set {rateSet}.");
            }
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

    /// <summary>The amount of an accrual is held to the balance and the rate set that it names itself, so that a wrong one of these is told once.</summary>
    /// <param name="accrual">The accrual.</param>
    /// <param name="account">Its account.</param>
    /// <param name="product">The product of the account.</param>
    /// <param name="dayCounts">The day counts of the core.</param>
    private static IEnumerable<string> OfItsAmount(Accrual accrual, Account account, Product product, DayCounts dayCounts)
    {
        var held = product.RateSets.Where(rateSet => rateSet.HoldsFrom <= accrual.Date).MaxBy(rateSet => (rateSet.HoldsFrom, rateSet.Number));
        if (accrual.RateSet != held?.Number)
        {
            var which = held is null ? "no rate set of its product" : Invariant($"the rate set {held.Number}");
            yield return Invariant($"its accrual of {accrual.Date:yyyy-MM-dd} is by the rate set {accrual.RateSet}, and {which} held on that date.");
        }

        if (product.RateSets.SingleOrDefault(rateSet => rateSet.Number == accrual.RateSet) is { } named)
        {
            var dayCount = dayCounts.Find(product.DayCount) ?? throw new InvalidOperationException($"The check was given no day count {product.DayCount}, by which the product {product.Code} pays.");
            var earned = OfADay(accrual.Balance, named.Tiers, dayCount.On(BusinessDate.FromDateOnly(accrual.Date)), account.Currency);
            if (accrual.Amount != earned)
            {
                yield return Invariant(
                    $"its accrual of {accrual.Date:yyyy-MM-dd} is of {accrual.Amount:0.########}, and by the rate set {named.Number} a balance of {accrual.Balance:0.####} earns {earned:0.########}.");
            }
        }
    }

    /// <summary>A day's interest (PE2 R15): each tier earns its rate on what of the balance lies between where it begins and where the next one does.</summary>
    private static decimal OfADay(decimal balance, IReadOnlyList<Tier> tiers, YearPart part, Currency currency)
    {
        var ends = tiers.Skip(1).Select(tier => tier.From).Append(decimal.MaxValue);
        var ofAYear = tiers.Zip(ends, (tier, end) => Math.Max(Math.Min(balance, end) - tier.From, 0m) * tier.Rate).Sum();
        return UnroundedAmount.FromCalculation(ofAYear * part.Days / (100m * part.DaysInYear), currency).Amount;
    }

    /// <param name="payment">The interest payment.</param>
    /// <param name="its">Its account.</param>
    /// <param name="before">What had accrued when its business date began.</param>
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
            yield return Invariant($"paid the accrued interest {payment.Accrued:0.########}, and the accruals and interest adjustments before it add up to {before:0.########}.");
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

    /// <param name="writeOff">The interest write-off.</param>
    /// <param name="its">Its account.</param>
    /// <param name="before">What had accrued when its business date began.</param>
    /// <param name="postings">The postings of interest, by id.</param>
    private static IEnumerable<string> OfAWriteOff(WriteOff writeOff, Interest its, decimal before, Dictionary<long, Posting> postings)
    {
        var rounded = -Rounded(writeOff.Accrued, its.Account.Currency);
        if (writeOff.Amount != rounded)
        {
            yield return Invariant($"is of {writeOff.Amount:0.####}, and the accrued interest {writeOff.Accrued:0.########} that it wrote off rounds to {-rounded:0.####}.");
        }

        if (writeOff.Accrued != before)
        {
            yield return Invariant($"wrote off the accrued interest {writeOff.Accrued:0.########}, and the accruals and interest adjustments before it add up to {before:0.########}.");
        }

        var posting = postings[writeOff.PostingId];
        var isIts = posting.Kind == "accrual" && posting.BookingDate == writeOff.Date && posting.ValueDate == writeOff.Date && posting.AskedBy == writeOff.By
            && posting.Lines is [{ Side: "debit", AccountId: null } debit, { Side: "credit", AccountId: null } credit]
            && debit.GlAccount == its.Product?.Expense.Number && credit.GlAccount == its.Product?.Payable.Number && debit.Amount == writeOff.Amount && credit.Amount == writeOff.Amount;
        if (!isIts)
        {
            yield return Invariant($"has a posting that is not that of an interest write-off of {writeOff.Amount:0.####}.");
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

    private static decimal Rounded(decimal amount, Currency currency) => UnroundedAmount.FromCalculation(amount, currency).Round(RoundingMode.HalfAwayFromZero).Amount;

    private static DateOnly Date(SqlDataReader row, int column) => row.GetFieldValue<DateOnly>(column);

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    /// <summary>The rows as the one transaction of the check sees them.</summary>
    private sealed class RowsOf(SqlConnection connection, SqlTransaction transaction) : IRows
    {
        public async Task<List<T>> Rows<T>(string query, Func<SqlDataReader, T> read)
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
    }

    private sealed record GlAccount(string Number, string Type);

    /// <summary>A product that names its GL accounts of interest.</summary>
    private sealed record Product(string Code, GlAccount Expense, GlAccount Payable, DayCountWord DayCount, IReadOnlyList<RateSet> RateSets);

    /// <param name="Number">Its number.</param>
    /// <param name="HoldsFrom">The date from which it holds.</param>
    /// <param name="Tiers">Its tiers, in their order.</param>
    private sealed record RateSet(int Number, DateOnly HoldsFrom, IReadOnlyList<Tier> Tiers);

    /// <param name="From">The balance from which it begins.</param>
    /// <param name="Rate">Its annual rate.</param>
    private sealed record Tier(decimal From, decimal Rate);

    private sealed record Account(long Id, string Number, Currency Currency, string? ProductCode, DateOnly OpenedOn, DateOnly? ClosedOn);

    private sealed record Accrual(long AccountId, DateOnly Date, decimal Amount, decimal Balance, int RateSet);

    /// <summary>The opening accrued interest of an account that was taken on.</summary>
    private sealed record Opening(long AccountId, decimal Amount, DateOnly AsAt);

    private sealed record InterestRow(long AccountId, decimal Amount, DateOnly Through);

    private sealed record Payment(long AccountId, DateOnly Date, decimal Accrued, decimal Amount, long PostingId, string PaidBy);

    private sealed record Adjustment(long AccountId, DateOnly Date, decimal Amount, DateOnly FirstValueDate, IReadOnlyList<AdjustedDay> Days);

    private sealed record AdjustedDay(DateOnly Date, decimal Before, decimal After, int RateSet, decimal Amount);

    private sealed record WriteOff(long AccountId, DateOnly Date, decimal Accrued, decimal Amount, long PostingId, string By);

    /// <summary>A line that names an account, as what it raises the balance by.</summary>
    private sealed record Movement(DateOnly BookingDate, DateOnly ValueDate, decimal Raises);

    private sealed record Line(string Side, string GlAccount, long? AccountId, decimal Amount);

    private sealed record Posting(long Id, string Reference, string Kind, DateOnly BookingDate, DateOnly ValueDate, string AskedBy, IReadOnlyList<Line> Lines)
    {
        public string Called => Invariant($"the posting {Reference} of {BookingDate:yyyy-MM-dd}");
    }

    /// <summary>An account with everything of its interest: its product when that names the GL accounts, and the rest in the order of their dates.</summary>
    private sealed record Interest(
        Account Account,
        Product? Product,
        IReadOnlyList<Accrual> Accruals,
        bool WasTakenOn,
        Opening? Opening,
        InterestRow? Row,
        IReadOnlyList<Payment> Payments,
        IReadOnlyList<Adjustment> Adjustments,
        IReadOnlyList<WriteOff> WriteOffs,
        IReadOnlyList<Movement> Movements)
    {
        /// <summary>
        /// The accrued interest as a date found it: the accruals and the interest adjustments before that date, from the interest payment or the write-off that came
        /// last before it (PE6 R12). Those of the date on which it started again count: they are made when that date closes. An opening accrued interest is an accrual
        /// of the day as at, which is before every date on which it can start again (MG3 R22).
        /// </summary>
        public decimal AccruedBefore(DateOnly date)
        {
            var from = Payments.Select(payment => payment.Date).Concat(WriteOffs.Select(writeOff => writeOff.Date)).Where(restart => restart < date).DefaultIfEmpty(DateOnly.MinValue).Max();
            var brought = Opening is { } opening && opening.AsAt >= from && opening.AsAt < date ? opening.Amount : 0m;
            return brought
                + Accruals.Where(accrual => accrual.Date >= from && accrual.Date < date).Sum(accrual => accrual.Amount)
                + Adjustments.Where(adjustment => adjustment.Date >= from && adjustment.Date < date).Sum(adjustment => adjustment.Amount);
        }
    }
}
