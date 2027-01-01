using System.Text;
using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG8 R15: the legacy figures: what the legacy bank did to each account after a date, in the bank's words, added up from the records of an extract. Nothing else is
/// worked out. They hold no name and no tax number, and the same extract and the same date give the same bytes.
/// </summary>
internal sealed record LegacyFigures(DateOnly Since, DateOnly AsAt, string Extract, IReadOnlyList<FiguresOfAnAccount> Accounts)
{
    /// <summary>The number of the form.</summary>
    private const int Form = 1;

    /// <summary>The figures of every account of an extract, whatever its state, in the ordinal order of the account numbers.</summary>
    /// <param name="extract">The extract.</param>
    /// <param name="since">The date after which a payment is one of the run. It is before the date that the extract is as at.</param>
    /// <exception cref="FiguresStopped">A record holds what has no word, or no money, of the bank.</exception>
    public static LegacyFigures Of(ExtractAsRead extract, DateOnly since)
    {
        var transactions = extract.Records[DataFile.Transactions].ToLookup(transaction => transaction.Text("account"));
        return new LegacyFigures(
            since,
            extract.AsAt,
            extract.ManifestSha256,
            [
                .. extract.Records[DataFile.Accounts]
                    .Select(account => FiguresOfAnAccount.Of(account, transactions[account.Text("externalId")], since))
                    .OrderBy(account => account.Number, StringComparer.Ordinal),
            ]);
    }

    /// <summary>UTF-8 with no byte order mark: the heading, and then a line for each account.</summary>
    public byte[] ToBytes() => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(
        string.Concat(Accounts.Select(account => account.Line).Prepend(Heading).Select(line => $"{line}\n")));

    private JsonLine Heading => new JsonLine().Whole("form", Form).Text("since", Member.Written(Since)).Text("asAt", Member.Written(AsAt)).Text("extract", Extract);
}

/// <summary>What the legacy bank holds of one account, and what it did to it.</summary>
/// <param name="Number">The account number.</param>
/// <param name="Currency">The currency.</param>
/// <param name="State"><c>open</c>, <c>closed</c> or <c>notOpened</c>.</param>
/// <param name="Balance">The balance.</param>
/// <param name="OnHold">What is on hold.</param>
/// <param name="TaxWithheldBefore">The tax that was withheld up to the date, that date included.</param>
/// <param name="Payments">What was paid and withheld on each date after it, in the order of the dates.</param>
internal sealed record FiguresOfAnAccount(
    string Number, string Currency, string State, decimal Balance, decimal OnHold, decimal TaxWithheldBefore, IReadOnlyList<PaymentOfADate> Payments)
{
    private static readonly Dictionary<string, string> States = new(StringComparer.Ordinal)
    {
        [LegacyCodes.Active] = "open",
        [LegacyCodes.Closed] = "closed",
        [LegacyCodes.Pending] = "notOpened",
    };

    private static readonly string[] Kinds =
        [LegacyCodes.Deposit, LegacyCodes.Withdrawal, LegacyCodes.Hold, LegacyCodes.Release, LegacyCodes.InterestPosting, LegacyCodes.WithholdTax];

    public JsonLine Line => new JsonLine()
        .Text("accountNumber", Number)
        .Text("currency", Currency)
        .Text("state", State)
        .Text("balance", ReadAmount.Plain(Balance))
        .Text("onHold", ReadAmount.Plain(OnHold))
        .Text("taxWithheldBefore", ReadAmount.Plain(TaxWithheldBefore))
        .Array("payments", Payments.Select(payment => new JsonLine()
            .Text("date", Member.Written(payment.Date))
            .Text("interest", ReadAmount.Plain(payment.Interest))
            .Text("tax", ReadAmount.Plain(payment.Tax))));

    public static FiguresOfAnAccount Of(ReadRecord account, IEnumerable<ReadRecord> transactions, DateOnly since)
    {
        var number = account.Text("externalId");
        var currency = MappingCurrency.Find(account.Text("currency"))?.Code ?? throw new FiguresStopped(number, "currency", "the bank has no such currency");
        var state = States.GetValueOrDefault(account.Text("status")) ?? throw new FiguresStopped(number, "status", "the bank has no word for it");
        var counted = transactions.ToList();
        if (counted.Exists(transaction => !Kinds.Contains(transaction.Text("transactionType"))))
        {
            throw new FiguresStopped(number, "transactionType", "a transaction is of a kind that the figures do not know");
        }

        // What was undone, and a posting that Fineract made anew, is reversed where it stands, and the new one stands beside it (LG6 R33 and R35).
        counted.RemoveAll(transaction => transaction.FlagOrNull("reversed") == true);
        var paid = counted.Where(transaction => transaction.Text("transactionType") is LegacyCodes.InterestPosting or LegacyCodes.WithholdTax).ToList();
        return new FiguresOfAnAccount(
            number,
            currency,
            state,
            MoneyOf(account, "accountBalance"),
            MoneyOf(account, "savingsAmountOnHold"),
            SumOf(LegacyCodes.WithholdTax, paid.Where(transaction => DateOf(transaction) <= since)),
            [
                .. paid.Where(transaction => DateOf(transaction) > since)
                    .GroupBy(DateOf)
                    .OrderBy(its => its.Key)
                    .Select(its => new PaymentOfADate(its.Key, SumOf(LegacyCodes.InterestPosting, its), SumOf(LegacyCodes.WithholdTax, its))),
            ]);
    }

    private static decimal MoneyOf(ReadRecord account, string member) =>
        account.Figure(member) is var amount && MappingCurrency.IsInMinorUnits(amount)
            ? amount
            : throw new FiguresStopped(account.Text("externalId"), member, "it is no whole number of minor units");

    private static DateOnly DateOf(ReadRecord transaction) => transaction.DateOrNull("date")!.Value;

    private static decimal SumOf(string kind, IEnumerable<ReadRecord> transactions) =>
        transactions.Where(transaction => transaction.Text("transactionType") == kind).Sum(transaction => transaction.Figure("amount"));
}

/// <summary>The interest that an account was posted on a date, and the tax that was withheld.</summary>
internal sealed record PaymentOfADate(DateOnly Date, decimal Interest, decimal Tax);

/// <summary>A record of which no legacy figure is made. The message names the account and the member, and never what stands there.</summary>
internal sealed class FiguresStopped(string account, string member, string why) : Exception($"The account {account}, {member}: {why}.");
