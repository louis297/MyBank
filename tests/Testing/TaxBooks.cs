using Microsoft.Data.SqlClient;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// The part of the check of interest that is about tax (PE4 R29): the tax data of the customers, and the withholdings of the interest payments. Only
/// <see cref="InterestBooks"/> calls it, in its own transaction.
/// </summary>
/// <remarks>It reads the tables itself. The treatment and the tax it asks the tax rule for, which the tests hold to figures that were worked out by hand.</remarks>
internal static class TaxBooks
{
    /// <summary>
    /// What is wrong with tax that the database does not refuse. An interest payment on the cycle under a product that names its tax payable has a withholding. A
    /// withholding is of an interest payment under a product that names its tax payable, a liability,
    /// and says the account, the currency and the customer of that. It names the tax data record that held for the customer on that date, and has the treatment
    /// and the rate that the tax rule gives for it, and the tax that the rule gives for the money. A tax above zero has its own posting, no other posting is of
    /// the kind <c>tax</c>, and each tax payable holds by such postings what was withheld under it. The tax data records of a customer are numbered from 1 with
    /// no gap, and none was set on a date to come.
    /// </summary>
    /// <param name="read">Reads rows in the transaction of the check.</param>
    /// <param name="businessDate">The business date.</param>
    /// <param name="rule">The tax rule of the test.</param>
    public static async Task<IReadOnlyList<string>> Problems(IRows read, DateOnly businessDate, ITaxRule rule)
    {
        var products = await read.Rows(
            "SELECT product.ProductCode, its.GlAccountNumber, its.GlAccountType FROM core.Product AS product " +
            "INNER JOIN core.GlAccount AS its ON its.GlAccountNumber = product.TaxPayableGlAccountNumber ORDER BY product.ProductCode",
            row => new Product(row.GetString(0), row.GetString(1), row.GetString(2)));
        var records = (await read.Rows(
            "SELECT CustomerNumber, TaxDataNumber, HoldsFrom, TaxNumber, ChosenRate, Exempt, SetOn FROM core.CustomerTaxData ORDER BY CustomerNumber, TaxDataNumber",
            row => new Record(
                row.GetString(0),
                row.GetInt32(1),
                Date(row, 2),
                new TaxData(row.IsDBNull(3) ? null : TaxNumber.Of(row.GetString(3)), row.IsDBNull(4) ? null : TaxRate.Of(row.GetDecimal(4)), row.GetBoolean(5)),
                Date(row, 6)))).ToLookup(record => record.Customer, StringComparer.Ordinal);
        var payments = await read.Rows(
            "SELECT payment.InterestPaymentId, payment.AccountId, account.AccountNumber, account.Currency, account.ProductCode, account.CustomerNumber, customer.CustomerKind, " +
            "payment.BusinessDate, payment.Amount, payment.OffCycle, payment.PaidBy FROM core.InterestPayment AS payment " +
            "INNER JOIN core.Account AS account ON account.AccountId = payment.AccountId " +
            "INNER JOIN core.Customer AS customer ON customer.CustomerNumber = account.CustomerNumber ORDER BY payment.AccountId, payment.BusinessDate",
            row => new Payment(
                row.GetInt64(0), row.GetInt64(1), row.GetString(2), row.GetString(3), row.IsDBNull(4) ? null : row.GetString(4), row.GetString(5), row.GetString(6), Date(row, 7),
                row.GetDecimal(8), row.GetBoolean(9), row.GetString(10)));
        var withholdings = (await read.Rows(
            "SELECT InterestPaymentId, AccountId, Currency, CustomerNumber, TaxDataNumber, Treatment, Rate, Amount, PostingId FROM core.Withholding",
            row => new Withheld(
                row.GetInt64(0), row.GetInt64(1), row.GetString(2), row.GetString(3), row.IsDBNull(4) ? null : row.GetInt32(4), row.GetString(5), row.IsDBNull(6) ? null : row.GetDecimal(6),
                row.GetDecimal(7), row.IsDBNull(8) ? null : row.GetInt64(8)))).ToDictionary(its => its.PaymentId);

        // The postings of the kind, and whatever a withholding says is its posting.
        const string OfTax = "(posting.PostingKind = N'tax' OR posting.PostingId IN (SELECT PostingId FROM core.Withholding WHERE PostingId IS NOT NULL)) ";
        var lines = (await read.Rows(
            "SELECT line.PostingId, line.Side, its.GlAccountNumber, line.AccountId, line.Amount FROM core.PostingLine AS line INNER JOIN core.GlAccount AS its ON its.GlAccountId = line.GlAccountId " +
            "INNER JOIN core.Posting AS posting ON posting.PostingId = line.PostingId WHERE " + OfTax + "ORDER BY line.PostingId, line.Place",
            row => (PostingId: row.GetInt64(0), Its: new Line(row.GetString(1), row.GetString(2), row.IsDBNull(3) ? null : row.GetInt64(3), row.GetDecimal(4))))).ToLookup(row => row.PostingId, row => row.Its);
        var postings = (await read.Rows(
            "SELECT posting.PostingId, posting.PostingReference, posting.PostingKind, posting.BookingDate, posting.ValueDate, posting.AskedBy FROM core.Posting AS posting WHERE " + OfTax +
            "ORDER BY posting.PostingId",
            row => new Posting(row.GetInt64(0), row.GetString(1), row.GetString(2), Date(row, 3), Date(row, 4), row.GetString(5), [.. lines[row.GetInt64(0)]]))).ToDictionary(posting => posting.Id);

        var payableOf = products.ToDictionary(product => product.Code, product => product.TaxPayable, StringComparer.Ordinal);
        var taxed = payments.Where(payment => withholdings.ContainsKey(payment.Id)).Select(payment => (Payment: payment, Its: withholdings[payment.Id])).ToList();
        return
        [
            .. products.Where(product => product.Type != "liability").Select(product => $"the product {product.Code}: the GL account {product.TaxPayable} of its tax payable is of the type {product.Type}."),
            .. records.SelectMany(its => OfTheRecords(its.Key, [.. its], businessDate)),
            .. payments.Where(payment => !payment.OffCycle && !withholdings.ContainsKey(payment.Id) && payment.Product is { } code && payableOf.ContainsKey(code))
                .Select(payment => Invariant($"the account {payment.AccountNumber}: its interest payment of {payment.Date:yyyy-MM-dd} has no withholding, and its product names a tax payable.")),
            .. taxed.SelectMany(its => OfAWithholding(
                its.Its, its.Payment, its.Payment.Product is { } code ? payableOf.GetValueOrDefault(code) : null, records, its.Its.PostingId is { } id ? postings[id] : null, rule)
                .Select(problem => Invariant($"the account {its.Payment.AccountNumber}: its interest payment of {its.Payment.Date:yyyy-MM-dd} {problem}"))),
            .. postings.Values.Where(posting => posting.Kind == "tax" && taxed.TrueForAll(its => its.Its.PostingId != posting.Id))
                .Select(posting => Invariant($"the posting {posting.Reference} of {posting.BookingDate:yyyy-MM-dd}: it is of the kind tax, and belongs to no withholding.")),
            .. products.Select(product => product.TaxPayable).Distinct(StringComparer.Ordinal).SelectMany(number => OfATaxPayable(
                number,
                postings.Values.Where(posting => posting.Kind == "tax").SelectMany(posting => posting.Lines).Where(line => line.GlAccount == number).Sum(line => line.Side == "credit" ? line.Amount : -line.Amount),
                taxed.Where(its => its.Payment.Product is { } code && payableOf.GetValueOrDefault(code) == number).Sum(its => its.Its.Amount))),
        ];
    }

    private static IEnumerable<string> OfTheRecords(string customer, IReadOnlyList<Record> records, DateOnly businessDate)
    {
        if (!records.Select(record => record.Number).SequenceEqual(Enumerable.Range(1, records.Count)))
        {
            yield return $"the customer {customer}: its tax data records have the numbers {string.Join(", ", records.Select(record => record.Number))}.";
        }

        foreach (var record in records.Where(record => record.SetOn > businessDate))
        {
            yield return Invariant($"the customer {customer}: its tax data record {record.Number} was set on {record.SetOn:yyyy-MM-dd}, and the business date is {businessDate:yyyy-MM-dd}.");
        }
    }

    /// <param name="its">The withholding.</param>
    /// <param name="payment">Its interest payment.</param>
    /// <param name="payable">The number of the tax payable of the account's product, or null.</param>
    /// <param name="records">The tax data records, by customer.</param>
    /// <param name="posting">The posting that it says is its own, or null.</param>
    /// <param name="rule">The tax rule.</param>
    private static IEnumerable<string> OfAWithholding(Withheld its, Payment payment, string? payable, ILookup<string, Record> records, Posting? posting, ITaxRule rule)
    {
        if (payable is null)
        {
            yield return "has a withholding, and its product names no tax payable.";
        }

        if (its.AccountId != payment.AccountId || its.Currency != payment.Currency)
        {
            yield return "has a withholding that says another account or another currency.";
        }

        var ofTheCustomer = records[payment.Customer].ToList();
        if (its.Customer != payment.Customer)
        {
            yield return $"has a withholding that says the customer {its.Customer}, and the customer of the account is {payment.Customer}.";
        }
        else if (!MayHaveHeld(ofTheCustomer, payment).Contains(its.Record))
        {
            yield return $"has a withholding by {Called(its.Record)} of the customer {its.Customer}, and what held was {Called(HoldingOn(ofTheCustomer, payment.Date))}.";
        }

        var taxData = its.Record is { } number ? records[its.Customer].Single(record => record.Number == number).TaxData : null;
        var treatment = rule.Treat(CustomerKinds.TryOf(payment.CustomerKind, out var kind) ? kind : throw new InvalidOperationException($"'{payment.CustomerKind}' is no customer kind."), taxData, BusinessDate.FromDateOnly(payment.Date));
        var (says, gives) = (Called(its.Treatment, its.Rate), Called(treatment.Treatment.Word(), treatment.Rate?.Value));
        if (says != gives)
        {
            yield return $"has a withholding of the treatment {says}, and the tax rule gives {gives}.";
        }

        var money = Money.Of(payment.Amount, Currency.FromCode(payment.Currency));
        var tax = its.Rate is { } rate ? rule.TaxOf(money, TaxRate.Of(rate)).Amount : 0m;
        if (its.Amount != tax)
        {
            yield return Invariant($"has a withholding of {its.Amount:0.####}, and the tax rule gives {tax:0.####} for {payment.Amount:0.####} at {its.Rate:0.##}.");
        }

        if (its.Amount > payment.Amount)
        {
            yield return Invariant($"has a withholding of {its.Amount:0.####}, which is more than the interest of {payment.Amount:0.####}.");
        }

        var isIts = posting is null || (posting.Kind == "tax" && posting.BookingDate == payment.Date && posting.ValueDate == payment.Date && posting.AskedBy == payment.PaidBy
            && posting.Lines is [{ Side: "debit" } debit, { Side: "credit", AccountId: null } credit]
            && debit.AccountId == payment.AccountId && credit.GlAccount == payable && debit.Amount == its.Amount && credit.Amount == its.Amount);
        if (!isIts)
        {
            yield return Invariant($"has a withholding whose posting is not that of a tax of {its.Amount:0.####}.");
        }
    }

    /// <summary>
    /// The numbers of the records that an interest payment may have been taxed by, with null for none. One on the cycle was made in the close of its date, when no
    /// more is set. One off the cycle was made at some moment of its date: after none of the records that were set on it, after the first, and so on to all.
    /// </summary>
    private static IEnumerable<int?> MayHaveHeld(IReadOnlyList<Record> records, Payment payment)
    {
        var setBefore = payment.OffCycle ? records.Count(record => record.SetOn < payment.Date) : records.Count;
        return Enumerable.Range(setBefore, records.Count - setBefore + 1).Select(count => HoldingOn(records.Take(count), payment.Date));
    }

    /// <summary>The number of the record that holds on the date: of those with the latest date that is not after it, the one that was written last.</summary>
    private static int? HoldingOn(IEnumerable<Record> records, DateOnly date) =>
        records.Where(record => record.HoldsFrom <= date).OrderBy(record => record.HoldsFrom).ThenBy(record => record.Number).LastOrDefault()?.Number;

    private static IEnumerable<string> OfATaxPayable(string number, decimal holds, decimal withheld)
    {
        if (holds != withheld)
        {
            yield return Invariant($"the GL account {number}: it holds {holds:0.####} by its lines of the kind tax, and the withholdings under it add up to {withheld:0.####}.");
        }
    }

    private static string Called(int? record) => record is { } number ? $"the record {number}" : "no tax data";

    private static string Called(string treatment, decimal? rate) => rate is { } its ? Invariant($"{treatment} at {its:0.##}") : treatment;

    private static DateOnly Date(SqlDataReader row, int column) => row.GetFieldValue<DateOnly>(column);

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    /// <summary>A product that names its tax payable.</summary>
    private sealed record Product(string Code, string TaxPayable, string Type);

    private sealed record Record(string Customer, int Number, DateOnly HoldsFrom, TaxData TaxData, DateOnly SetOn);

    /// <summary>An interest payment, with what its account says.</summary>
    private sealed record Payment(
        long Id, long AccountId, string AccountNumber, string Currency, string? Product, string Customer, string CustomerKind, DateOnly Date, decimal Amount, bool OffCycle, string PaidBy);

    private sealed record Withheld(long PaymentId, long AccountId, string Currency, string Customer, int? Record, string Treatment, decimal? Rate, decimal Amount, long? PostingId);

    private sealed record Line(string Side, string GlAccount, long? AccountId, decimal Amount);

    private sealed record Posting(long Id, string Reference, string Kind, DateOnly BookingDate, DateOnly ValueDate, string AskedBy, IReadOnlyList<Line> Lines);
}

/// <summary>Reads rows in the transaction of a check.</summary>
internal interface IRows
{
    Task<List<T>> Rows<T>(string query, Func<SqlDataReader, T> read);
}
