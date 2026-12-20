namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG5 R10, R11: the search of every account, the counts of transactions by business date and kind, the sums by
/// currency and kind, and what is reversed.
/// </summary>
public sealed class ReportTransactionsTests : ReportFixture
{
    private static string Search(long id, int page) => $"GET /savingsaccounts/{id}/transactions/search?offset={page}&limit=200&orderBy=id&sortOrder=ASC";

    private IEnumerable<string> Searches => Bank.Requests.Where(request => request.Contains("/transactions/search", StringComparison.Ordinal));

    private FakeBank.Account FirstActive(string product) =>
        Bank.Accounts.Values.Where(account => account.Status == 300 && account.ProductId == Bank.Products[product]).OrderBy(account => account.Id).First();

    private FakeBank.Account NewAccount(string number)
    {
        var customer = Bank.AddCustomer(new FakeBank.Customer { ExternalId = "TEST-" + number, LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = First });
        return Bank.AddAccount(new FakeBank.Account
        {
            ExternalId = number, ClientId = customer.Id, ProductId = Bank.Products["SNZD"], Status = 300, SubmittedOn = First, ApprovedOn = First, ActivatedOn = First,
        });
    }

    [Test]
    public async Task The_transactions_lines_are_what_the_plans_and_the_tests_interest_give()
    {
        await Report();

        Assert.That(LinesOf("transactions"), Is.EqualTo(Counted("transactions", ExpectedTransactions.Select(each => $"{Text(each.Date)} {each.Kind}"))), Error.ToString());
        Assert.That(LinesOf("transactions"), Has.Member("transactions 2026-11-10 interestPosting 4"));
        Assert.That(LinesOf("reversed"), Is.Empty);
    }

    [Test]
    public async Task The_sum_lines_are_the_counts_and_the_sums_of_the_amounts_for_each_currency_and_kind()
    {
        await Report();

        var expected = ExpectedTransactions
            .GroupBy(each => (each.Currency, each.Kind))
            .Select(kind => $"sum {kind.Key.Currency} {kind.Key.Kind} {kind.Count()} {Amount(kind.Sum(each => each.Amount))}")
            .Order(StringComparer.Ordinal);
        Assert.That(LinesOf("sum"), Is.EqualTo(expected), Error.ToString());
        Assert.That(LinesOf("sum"), Has.Member("sum NZD interestPosting 3 3.68"));
        Assert.That(LinesOf("sum"), Has.Member("sum USD withholdTax 1 0.12"));
    }

    [Test]
    public async Task The_search_is_sent_once_for_each_account_by_Fineracts_id_with_no_date()
    {
        var empty = NewAccount("TEST-EMPTY");

        await Report();

        Assert.That(Searches, Is.EqualTo(Bank.Accounts.Values.OrderBy(account => account.Id).Select(account => Search(account.Id, 0))), Error.ToString());
        Assert.That(Searches.Count(search => search == Search(empty.Id, 0)), Is.EqualTo(1));
        Assert.That(Searches, Has.None.Contains("Date"));
    }

    [Test]
    public async Task An_account_with_450_transactions_is_searched_three_times_with_the_offsets_0_1_and_2()
    {
        var account = NewAccount("TEST-MANY");
        for (var i = 0; i < 450; i++)
        {
            Bank.AddTransaction(account, FakeBank.Deposit, 1m, Tenth, $"TEST-{i}");
        }

        await Report();

        Assert.That(Searches.Where(search => search.StartsWith($"GET /savingsaccounts/{account.Id}/", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            Search(account.Id, 0), Search(account.Id, 1), Search(account.Id, 2),
        }), Error.ToString());
        var planned = ExpectedTransactions.Count(each => each.Date == Tenth && each.Kind == "deposit");
        Assert.That(LinesOf("transactions"), Has.Member($"transactions 2026-11-10 deposit {planned + 450}"));
    }

    [Test]
    public async Task A_reversed_deposit_is_counted_apart_and_is_in_no_sum()
    {
        var account = FirstActive("SNZD");
        var reversed = Bank.AddTransaction(account, FakeBank.Deposit, 1000m, new DateOnly(2026, 11, 9), "TEST-REVERSED");
        reversed.Reversed = true;

        await Report();

        Assert.That(LinesOf("reversed"), Is.EqualTo(new[] { "reversed 2026-11-09 deposit 1" }), Error.ToString());
        Assert.That(LinesOf("transactions"), Is.EqualTo(Counted("transactions", ExpectedTransactions.Select(each => $"{Text(each.Date)} {each.Kind}"))));
        var deposits = ExpectedTransactions.Where(each => each is { Currency: "NZD", Kind: "deposit" }).ToList();
        Assert.That(LinesOf("sum"), Has.Member($"sum NZD deposit {deposits.Count} {Amount(deposits.Sum(each => each.Amount))}"));
    }

    [Test]
    public async Task An_interest_posting_of_nothing_is_counted_and_adds_nothing()
    {
        Bank.AddTransaction(NewAccount("TEST-NOTHING"), FakeBank.InterestPosting, 0.000000m, Tenth, null);

        await Report();

        Assert.That(LinesOf("transactions"), Has.Member("transactions 2026-11-10 interestPosting 5"), Error.ToString());
        Assert.That(LinesOf("sum"), Has.Member("sum NZD interestPosting 4 3.68"));
    }

    [Test]
    public async Task A_kind_of_the_tests_own_making_is_counted_and_added_under_its_name()
    {
        Bank.AddTransaction(FirstActive("SUSD"), FakeBank.FeeDeduction, 2.50m, Tenth, null);

        await Report();

        Assert.That(LinesOf("transactions"), Has.Member("transactions 2026-11-10 feeDeduction 1"), Error.ToString());
        Assert.That(LinesOf("sum"), Has.Member("sum USD feeDeduction 1 2.50"));
    }

    [Test]
    public async Task A_transaction_is_counted_on_its_date_and_not_on_a_later_submitted_date()
    {
        var late = Bank.AddTransaction(NewAccount("TEST-LATE"), FakeBank.Deposit, 5m, new DateOnly(2026, 11, 2), null);
        late.SubmittedOn = new DateOnly(2026, 11, 9);

        await Report();

        var planned = ExpectedTransactions.Count(each => each.Date == new DateOnly(2026, 11, 2) && each.Kind == "deposit");
        Assert.That(LinesOf("transactions"), Has.Member($"transactions 2026-11-02 deposit {planned + 1}"), Error.ToString());
    }
}
