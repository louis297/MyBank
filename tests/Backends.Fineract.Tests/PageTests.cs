using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R14, R18, R20 and R21: a page of an account's journal, and the position after it.</summary>
public sealed class PageTests : AdapterFixture
{
    [Test]
    public async Task From_the_start_it_reads_200_from_offset_0_and_the_position_names_the_last_entry()
    {
        var bank = await OpenBank();
        bank.StandIn.NextEntryId = 41;
        bank.Account.Deposit(10m);
        bank.Account.Deposit(20m);
        bank.Account.Withdraw(5m);

        var page = await bank.Page();

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1", "S2", "S3" }));
        Assert.That(page.Position, Is.EqualTo(IntakePosition.Of("1:3:43")));
        Assert.That((page.IsLast, page.Balance), Is.EqualTo((true, Nzd(25m))));
        AssertRead(bank, "0", "200");
    }

    [Test]
    public async Task After_a_position_it_reads_the_anchor_and_200_more_and_gives_what_follows_the_anchor()
    {
        var bank = await OpenBank();
        Deposits(bank, 3);
        var first = await bank.Page();
        Deposits(bank, 2);

        var second = await bank.Page(first.Position);

        Assert.That(Bank.Ids(second), Is.EqualTo(new[] { "S4", "S5" }));
        Assert.That(second.Position, Is.EqualTo(IntakePosition.Of("1:5:5")));
        AssertRead(bank, "2", "201");

        // What was given before is given again the same, after more was written (CH2 R26).
        var again = await bank.OnePage();
        Assert.That(again.Items.Take(3), Is.EqualTo(first.Items));
    }

    [Test]
    public async Task With_nothing_new_it_is_the_last_page_with_no_item_and_the_same_position()
    {
        var bank = await OpenBank();
        Deposits(bank, 5);
        var end = IntakePosition.Of("1:5:5");

        var page = await bank.Page(end);

        Assert.That(page.Items, Is.Empty);
        Assert.That((page.Position, page.IsLast, page.Balance), Is.EqualTo((end, true, Nzd(5m))));
    }

    [Test]
    public async Task An_empty_journal_has_no_item_and_no_position_and_a_balance_of_zero()
    {
        var bank = await OpenBank();

        var page = await bank.Page();

        Assert.That(page.Items, Is.Empty);
        Assert.That((page.Position, page.IsLast, page.Balance), Is.EqualTo(((IntakePosition?)null, true, Nzd(0m))));
    }

    [Test]
    public async Task A_journal_of_450_entries_is_three_pages_and_only_the_last_has_the_balance()
    {
        var bank = await OpenBank();
        Deposits(bank, 450);

        var pages = await Pages(bank);

        Assert.That(pages.Select(page => page.Items.Count), Is.EqualTo(new[] { 200, 200, 50 }));
        Assert.That(pages.Select(page => page.Position?.Text), Is.EqualTo(new[] { "1:200:200", "1:400:400", "1:450:450" }));
        Assert.That(pages.Select(page => page.IsLast), Is.EqualTo(new[] { false, false, true }));
        Assert.That(pages.Select(page => page.Balance), Is.EqualTo(new[] { null, null, Nzd(450m) }));
        Assert.That(pages.SelectMany(Bank.Ids), Is.EqualTo(Enumerable.Range(1, 450).Select(id => $"S{id}")));
    }

    [Test]
    public async Task A_page_of_exactly_200_is_not_the_last_and_the_next_has_none_and_is()
    {
        var bank = await OpenBank();
        Deposits(bank, 200);

        var pages = await Pages(bank);

        Assert.That(pages.Select(page => (page.Items.Count, page.IsLast)), Is.EqualTo(new[] { (200, false), (0, true) }));
    }

    [Test]
    public async Task Each_account_has_its_own_entries_and_counts_its_own_places()
    {
        var bank = await OpenBank();
        var other = bank.StandIn.AddAccount("99-0001-0000010-000", bank.Account.ProductId);
        for (var n = 0; n < 3; n++)
        {
            bank.Account.Deposit(1m);
            other.Deposit(2m);
        }

        var one = await bank.Page();
        var two = await bank.Page(account: other);

        Assert.That((Bank.Ids(one), one.Position!.Text), Is.EqualTo((new[] { "S1", "S3", "S5" }, "1:3:5")));
        Assert.That((Bank.Ids(two), two.Position!.Text), Is.EqualTo((new[] { "S2", "S4", "S6" }, "1:3:6")));
    }

    [Test]
    public async Task A_hold_a_release_and_an_interest_posting_of_zero_are_not_activity()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(21m);
        bank.Account.Release(bank.Account.Hold(5m));
        bank.Account.PostInterest(0m);

        Assert.That(Bank.Ids(await bank.Page()), Is.EqualTo(new[] { "S1" }));
    }

    [Test]
    public async Task An_entry_of_zero_is_no_item_and_has_its_place()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1m);
        bank.Account.Deposit(0m);

        var page = await bank.Page();

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1" }));
        Assert.That(page.Position!.Text, Is.EqualTo("1:2:2"));
        Assert.That((await bank.Page(page.Position)).Items, Is.Empty);
    }

    [TestCase("JPY", 0, 1050)]
    [TestCase("KWD", 3, 1.234)]
    public async Task The_balance_is_in_the_minor_unit_of_the_currency(string currency, int decimalPlaces, decimal amount)
    {
        var bank = await OpenBank();
        var account = bank.StandIn.AddAccount("99-0001-0000010-000", bank.StandIn.AddProduct("C" + currency, currency, decimalPlaces, controlAccountId: 5));
        account.Deposit(amount);

        var page = await bank.Page(account: account);

        Assert.That(page.Balance, Is.EqualTo(Money.Of(amount, Currency.FromCode(currency))));
        Assert.That(((Movement)page.Items.Single()).Amount, Is.EqualTo(page.Balance));
    }

    [Test]
    public async Task An_unreadable_entry_is_given_at_its_place_and_the_page_goes_on()
    {
        var bank = await OpenBank();
        Deposits(bank, 3);
        bank.StandIn.AnswerNextWith(200, Journal([1, 2, 3], entry => entry == 2 ? "S9" : null), Bank.IsJournal);

        var page = await bank.OnePage();

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1", "J2", "S3" }));
        Assert.That(page.Items[1], Is.TypeOf<UnreadableItem>());
    }

    [TestCase("2:3:17")]
    [TestCase("1:3")]
    [TestCase("1:0:17")]
    [TestCase("1:3:0")]
    [TestCase("1:x:17")]
    [TestCase("1:3:17:1")]
    [TestCase("1:+3:17")]
    [TestCase("1:99999999999999999999:17")]
    [TestCase("S17")]
    public async Task A_position_the_adapter_cannot_read_makes_the_call_throw(string position)
    {
        var bank = await OpenBank();

        Assert.That(async () => await bank.Ask(IntakePosition.Of(position)), Throws.ArgumentException);
        Assert.That(bank.StandIn.Requests, Is.Empty);
    }

    private static IEnumerable<TestCaseData> Unusable =>
    [
        new TestCaseData(Journal([1, 3, 2])).SetArgDisplayNames("ids that do not rise"),
        new TestCaseData(Journal([1, 1])).SetArgDisplayNames("one id twice"),
        new TestCaseData(Journal([1, 2], entity: 7)).SetArgDisplayNames("an entry of another account"),
        new TestCaseData(Journal([1, 2], gl: 7)).SetArgDisplayNames("an entry on another GL account"),
        new TestCaseData("{\"totalFilteredRecords\":0}").SetArgDisplayNames("no pageItems"),
        new TestCaseData("{\"pageItems\":[{\"entityId\":1,\"glAccountId\":3}]}").SetArgDisplayNames("an entry with no id"),
        new TestCaseData(Journal([.. Enumerable.Range(1, 201)])).SetArgDisplayNames("more entries than were asked for"),
    ];

    [TestCaseSource(nameof(Unusable))]
    public async Task A_journal_that_is_not_the_accounts_is_unusable(string journal)
    {
        var bank = await OpenBank();
        bank.StandIn.AnswerNextWith(200, journal, Bank.IsJournal);

        Assert.That(await bank.Unreachable(), Does.Contain("GET /journalentries").And.Contain("unusable").And.Contain("200"));
    }

    private static Money Nzd(decimal amount) => Money.Of(amount, Currency.FromCode("NZD"));

    private static void Deposits(Bank bank, int count)
    {
        for (var n = 0; n < count; n++)
        {
            bank.Account.Deposit(1m);
        }
    }

    private static async Task<List<ActivityPage>> Pages(Bank bank)
    {
        var pages = new List<ActivityPage> { await bank.Page() };
        while (!pages[^1].IsLast && pages.Count < 10)
        {
            pages.Add(await bank.Page(pages[^1].Position));
        }

        return pages;
    }

    private static void AssertRead(Bank bank, string offset, string limit)
    {
        var read = bank.StandIn.Requests.Last(Bank.IsJournal);
        Assert.That((read.Parameter("offset"), read.Parameter("limit")), Is.EqualTo((offset, limit)));
    }

    /// <summary>A journal of deposits of 1.00 with these entry ids, each of the transaction of the same number unless another is given.</summary>
    private static string Journal(int[] ids, Func<int, string?>? transaction = null, int entity = 1, int gl = 3) =>
        "{\"totalFilteredRecords\":0,\"pageItems\":[" + string.Join(',', ids.Select(id =>
            $$$"""
            {"id":{{{id}}},"glAccountId":{{{gl}}},"entityId":{{{entity}}},"transactionDate":[2026,12,1],"submittedOnDate":[2026,12,1],
             "entryType":{"value":"CREDIT"},"amount":1.000000,"currency":{"code":"NZD"},"transactionId":"{{{transaction?.Invoke(id) ?? "S" + id}}}",
             "transactionDetails":{"transactionId":{{{id}}},"transactionType":{"code":"savingsAccountTransactionType.deposit"} } }
            """)) + "]}";
}
