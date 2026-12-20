using System.Globalization;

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
public sealed record GlFigure(GlAccount Account, GlAccountType Type, GlSide Side, ExactAmount Amount)
{
    /// <summary>The side on which an account of this type has its figure.</summary>
    public static GlSide SideOf(GlAccountType type) => type is GlAccountType.Asset or GlAccountType.Expense ? GlSide.Debit : GlSide.Credit;

    /// <summary>The figure as an amount on the side of its type: below zero when the row put it on the other side.</summary>
    public ExactAmount OnItsSide => Side == SideOf(Type) ? Amount : ExactAmount.Zero(Amount.Currency).Minus(Amount);

    /// <summary>R18: its line of the report.</summary>
    public string Line => $"gl {Account.Code} {(Side == GlSide.Debit ? "debit" : "credit")} {Amount.Text}";
}

/// <summary>
/// Two figures a check compares, and what each is. The second is null when Fineract gave none: a running balance
/// whose <c>runningBalanceComputed</c> is not true (R15).
/// </summary>
public sealed record CheckPair(string First, ExactAmount FirstAmount, string Second, ExactAmount? SecondAmount)
{
    public bool Agrees => SecondAmount is { } second && second.SameAs(FirstAmount);

    public string Explanation => $"{First} is {FirstAmount.Text}, and {Second} is {(SecondAmount is { } second ? second.Text : "not computed")}";
}

/// <summary>
/// LG5 R16: a check, for one currency: its name and the figures it compared. It agrees exactly when every pair is
/// equal. <c>running-balances</c> holds one pair for each GL account of the currency.
/// </summary>
public sealed record Check(string Currency, string Name, IReadOnlyList<CheckPair> Pairs)
{
    public const string TrialBalance = "trial-balance";
    public const string Deposits = "deposits";
    public const string RunningBalances = "running-balances";
    public const string Movements = "movements";

    public bool Agrees => Pairs.All(pair => pair.Agrees);

    /// <summary>R16: its line of the report.</summary>
    public string Line => $"check {Currency} {Name} {(Agrees ? "agrees" : "differs")}";

    /// <summary>R17: its line on standard error when it differs, with the pairs that differ.</summary>
    public string Explanation =>
        $"The check {Name} differs for {Currency}: {string.Join("; ", Pairs.Where(pair => !pair.Agrees).Select(pair => pair.Explanation))}.";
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

    /// <summary>R8: what a customer with no legal form, and an account with no interest date, are counted under.</summary>
    public const string None = "none";

    private const string CustomerDeposits = "2010";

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
    public string Text => string.Concat(Lines.Select(line => line + "\n"));

    public bool Differs => Checks.Any(check => !check.Agrees);

    /// <summary>
    /// Makes the report of these figures, or refuses it (R7, R14): an amount or a figure that needs more decimal
    /// places than its currency has, a currency the table does not have, or a row of Fineract's report that names a
    /// <c>glcode</c> the chart does not have, or that has both figures or neither.
    /// </summary>
    public static ControlReport Make(ReportFigures figures)
    {
        var lines = new List<string> { $"control-report {Form}", $"as-at {Date(figures.AsAt)}" };

        // R8: customers.
        lines.AddRange(Counted("customers", figures.Customers.Select(customer => $"{customer.LegalForm} {customer.State}")));
        lines.Add(Numbers("customer-numbers", figures.Customers.Select(customer => customer.ExternalId)));

        // R9: accounts.
        var accounts = figures.Accounts.Select(account => (Account: account, Currency: CurrencyOf(account))).ToList();
        lines.AddRange(Counted("accounts", accounts.Select(held => $"{held.Account.Product} {held.Currency.Code} {held.Account.State}")));
        lines.Add(Numbers("account-numbers", accounts.Select(held => held.Account.ExternalId)));

        // R10, R11: transactions.
        var transactions = (
            from held in accounts
            from transaction in held.Account.Transactions
            select (Transaction: transaction, Amount: Fit(
                transaction.Amount,
                held.Currency,
                $"The amount of a {transaction.Kind} of {held.Account.Named} dated {Date(transaction.Date)}"))).ToList();
        var counted = transactions.Where(held => !held.Transaction.Reversed).ToList();
        lines.AddRange(Counted("transactions", counted.Select(held => $"{Date(held.Transaction.Date)} {held.Transaction.Kind}")));
        lines.AddRange(Counted("reversed", transactions.Where(held => held.Transaction.Reversed).Select(held => $"{Date(held.Transaction.Date)} {held.Transaction.Kind}")));
        lines.AddRange(Ordered(
            from held in counted
            group held.Amount by (held.Amount.Currency, held.Transaction.Kind) into kind
            let line = $"sum {kind.Key.Currency.Code} {kind.Key.Kind} {kind.Count()}"
            select $"{line} {Figure(Sum(kind.Key.Currency, kind), line)}"));

        // R12, R13: balances, holds and interest, for each currency of the table.
        var balances = new Dictionary<Currency, ExactAmount>();
        var movements = new Dictionary<Currency, ExactAmount>();
        List<string>[] kinds = [[], [], [], []];
        var (balanceLines, onHoldLines, interestLines, interestAsAtLines) = (kinds[0], kinds[1], kinds[2], kinds[3]);
        foreach (var currency in CurrencyTable.All)
        {
            var inCurrency = accounts.Where(held => held.Currency == currency).Select(held => held.Account).ToList();
            var balance = Sum(currency, inCurrency.Select(account => Fit(account.Balance, currency, $"The balance of {account.Named}")));
            balances[currency] = balance;
            balanceLines.Add($"balances {currency.Code} {inCurrency.Count} {Figure(balance, "balances")}");

            var held = inCurrency.Select(account => (account, Amount: Fit(account.OnHold, currency, $"The amount on hold of {account.Named}")))
                .Where(onHold => onHold.Amount.Value > 0m).ToList();
            onHoldLines.Add($"on-hold {currency.Code} {held.Count} {Figure(Sum(currency, held.Select(onHold => onHold.Amount)), "on-hold")}");

            var interest = inCurrency.Select(account => (account.InterestAsAt, Amount: Fit(account.InterestNotPosted, currency, $"The interest not posted of {account.Named}"))).ToList();
            interestLines.Add($"interest-not-posted {currency.Code} {Figure(Sum(currency, interest.Select(each => each.Amount)), "interest-not-posted")}");
            interestAsAtLines.AddRange(
                from each in interest
                group each.Amount by each.InterestAsAt is { } date ? Date(date) : None into date
                select $"interest-as-at {currency.Code} {date.Key} {date.Count()} {Figure(Sum(currency, date), "interest-as-at")}");

            movements[currency] = Sum(currency,
                from transaction in transactions
                where transaction.Amount.Currency == currency && transaction.Transaction.MovesMoney
                select transaction.Transaction.Entry == EntryType.Credit
                    ? transaction.Amount
                    : ExactAmount.Zero(currency).Minus(transaction.Amount));
        }

        foreach (var kind in kinds)
        {
            lines.AddRange(Ordered(kind));
        }

        // R14: the trial balance.
        var gl = GlFigures(figures);
        lines.AddRange(Ordered(gl.Values.Select(figure => figure.Line)));
        var trialBalance = new List<string>();
        var checks = new List<Check>();
        foreach (var currency in CurrencyTable.All)
        {
            var ofCurrency = gl.Values.Where(figure => figure.Account.Currency == currency.Code).ToList();
            var debits = Sum(currency, ofCurrency.Where(figure => figure.Side == GlSide.Debit).Select(figure => figure.Amount));
            var credits = Sum(currency, ofCurrency.Where(figure => figure.Side == GlSide.Credit).Select(figure => figure.Amount));
            trialBalance.Add($"trial-balance {currency.Code} {Figure(debits, "trial-balance")} {Figure(credits, "trial-balance")}");

            // R16: the checks.
            var deposits = gl[$"{CustomerDeposits}-{currency.Code}"];
            checks.Add(new Check(currency.Code, Check.TrialBalance, [new("the sum of the debit figures", debits, "the sum of the credit figures", credits)]));
            checks.Add(new Check(currency.Code, Check.Deposits, [new("the sum of the accounts' balances", balances[currency], $"the figure of {deposits.Account.Code}", deposits.OnItsSide)]));
            checks.Add(new Check(currency.Code, Check.RunningBalances, [.. ofCurrency.Select(figure => RunningBalance(figures, figure))]));
            checks.Add(new Check(currency.Code, Check.Movements, [new("the credits less the debits of the transactions that move money", movements[currency], "the sum of the accounts' balances", balances[currency])]));
        }

        lines.AddRange(Ordered(trialBalance));
        lines.AddRange(Ordered(checks.Select(check => check.Line)));
        return new ControlReport(figures.AsAt, lines, [.. checks.OrderBy(check => check.Line, StringComparer.Ordinal)]);
    }

    /// <summary>
    /// R14: the figure of each GL account of the chart, by <c>glCode</c>, in the order of the chart: that of its row,
    /// or zero on the side of its type in <c>GET /glaccounts</c>.
    /// </summary>
    private static Dictionary<string, GlFigure> GlFigures(ReportFigures figures)
    {
        var rows = new Dictionary<string, TrialBalanceRow>();
        foreach (var row in figures.TrialBalance)
        {
            const string Report = "Fineract's report Trial Balance Table";
            if (ReferenceData.GlAccounts.All(account => account.Code != row.GlCode))
            {
                throw new ReportRefused($"{Report} has a row for the GL account {row.GlCode}, which the chart of accounts does not have.");
            }

            if ((row.Debit is null) == (row.Credit is null))
            {
                throw new ReportRefused($"{Report} has a row for {row.GlCode} with {(row.Debit is null ? "neither a debit nor a credit figure" : "both a debit and a credit figure")}.");
            }

            if (!rows.TryAdd(row.GlCode, row))
            {
                throw new ReportRefused($"{Report} has two rows for {row.GlCode}.");
            }
        }

        var figuresOf = new Dictionary<string, GlFigure>();
        foreach (var account in ReferenceData.GlAccounts)
        {
            var currency = CurrencyTable.Find(account.Currency)!;
            var type = figures.GlAccounts.FirstOrDefault(listed => listed.GlCode == account.Code)?.Type ?? account.Type;
            figuresOf[account.Code] = rows.TryGetValue(account.Code, out var row)
                ? new GlFigure(
                    account,
                    type,
                    row.Debit is not null ? GlSide.Debit : GlSide.Credit,
                    Fit((row.Debit ?? row.Credit)!.Value, currency, $"The figure of {account.Code} in Fineract's report Trial Balance Table"))
                : new GlFigure(account, type, GlFigure.SideOf(type), ExactAmount.Zero(currency));
        }

        return figuresOf;
    }

    /// <summary>
    /// R16, <c>running-balances</c>: a GL account with an entry dated up to <c>D</c> has a running balance equal to its
    /// figure; one with none has the figure zero.
    /// </summary>
    private static CheckPair RunningBalance(ReportFigures figures, GlFigure figure)
    {
        var code = figure.Account.Code;
        var currency = figure.Amount.Currency;
        var first = $"the figure of {code}";
        var latest = figures.LatestEntries.FirstOrDefault(entry => entry.GlCode == code);
        return latest is null
            ? new CheckPair(first, figure.OnItsSide, $"zero, for {code} has no journal entry", ExactAmount.Zero(currency))
            : new CheckPair(
                first,
                figure.OnItsSide,
                $"the running balance of its latest journal entry",
                latest.RunningBalance is { } balance ? Fit(balance, currency, $"The running balance of {code}") : null);
    }

    private static Currency CurrencyOf(ReportedAccount account) =>
        CurrencyTable.Find(account.Currency)
        ?? throw new ReportRefused($"{Capital(account.Named)} is in the currency {account.Currency}, which the currency table does not have.");

    /// <summary>R7: an amount Fineract gave, which must fit its currency. The refusal names the figure.</summary>
    private static ExactAmount Fit(decimal value, Currency currency, string figure)
    {
        var amount = new ExactAmount(value, currency);
        return amount.Fits
            ? amount
            : throw new ReportRefused(
                $"{figure} is {value.ToString(CultureInfo.InvariantCulture)} {currency.Code}, which needs more decimal places than " +
                $"{currency.Code} has ({currency.DecimalPlaces}). The report rounds nothing.");
    }

    /// <summary>R7: the text of a figure of the report, or a refusal that names it.</summary>
    private static string Figure(ExactAmount amount, string line) =>
        Fit(amount.Value, amount.Currency, $"The figure of the line {line} for {amount.Currency.Code}").Text;

    private static ExactAmount Sum(Currency currency, IEnumerable<ExactAmount> amounts) =>
        amounts.Aggregate(ExactAmount.Zero(currency), (sum, amount) => sum.Plus(amount));

    /// <summary>The lines of one kind, one for each key that occurs, with its count.</summary>
    private static IEnumerable<string> Counted(string kind, IEnumerable<string> keys) =>
        Ordered(keys.GroupBy(key => key, StringComparer.Ordinal).Select(key => $"{kind} {key.Key} {key.Count()}"));

    private static string Numbers(string kind, IEnumerable<string?> ids)
    {
        var digest = Digest.Of(ids.OfType<string>());
        return $"{kind} {digest.Count} {digest.Sha256}";
    }

    private static IEnumerable<string> Ordered(IEnumerable<string> lines) => lines.Order(StringComparer.Ordinal);

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
