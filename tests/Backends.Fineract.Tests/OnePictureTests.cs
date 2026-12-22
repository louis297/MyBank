using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.FineractStandIn;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R23: the last page and its balance are one picture of the account.</summary>
public sealed class OnePictureTests : AdapterFixture
{
    [Test]
    public async Task Quiet_it_reads_the_account_the_product_the_journal_the_account_the_end_of_the_journal_and_the_transactions()
    {
        var bank = await OpenBank();
        Deposits(bank, 3);

        var page = await bank.OnePage();

        Assert.That((page.IsLast, page.Balance), Is.EqualTo((true, Nzd(3m))));
        Assert.That(bank.StandIn.Requests.Select(request => request.PathAndQuery), Is.EqualTo(new[]
        {
            "/savingsaccounts/external-id/99-0001-0000002-000",
            "/savingsproducts/1",
            "/journalentries?savingsId=1&glAccountId=3&orderBy=id&sortOrder=ASC&offset=0&limit=200&transactionDetails=true",
            "/savingsaccounts/external-id/99-0001-0000002-000",
            "/journalentries?savingsId=1&glAccountId=3&orderBy=id&sortOrder=ASC&offset=2&limit=2",
            "/savingsaccounts/1/transactions/1",
            "/savingsaccounts/1/transactions/2",
            "/savingsaccounts/1/transactions/3",
        }));
    }

    [Test]
    public async Task With_an_empty_journal_the_second_look_is_at_its_first_place()
    {
        var bank = await OpenBank();

        var page = await bank.OnePage();

        Assert.That((page.IsLast, page.Balance), Is.EqualTo((true, Nzd(0m))));
        var look = bank.StandIn.Requests[^1];
        Assert.That((Bank.IsLook(look), look.Parameter("offset"), look.Parameter("limit")), Is.EqualTo((true, "0", "1")));
    }

    [Test]
    public async Task A_page_that_is_not_the_last_needs_no_balance_and_no_second_look()
    {
        var bank = await OpenBank();
        Deposits(bank, 200);

        Assert.That((await bank.OnePage()).IsLast, Is.False);
        Assert.That(bank.StandIn.Requests.Count(request => !Bank.IsTransaction(request)), Is.EqualTo(3));
    }

    [Test]
    public async Task The_balance_is_the_account_balance_and_not_what_is_available()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(21m);
        bank.Account.Hold(5m);

        Assert.That((await bank.OnePage()).Balance, Is.EqualTo(Nzd(21m)));
    }

    [TestCase(true, Description = "Between the page and the balance.")]
    [TestCase(false, Description = "Between the balance and the second look.")]
    public async Task A_write_while_it_reads_makes_the_page_not_the_last_and_the_next_call_has_it(bool beforeTheBalance)
    {
        var bank = await OpenBank();
        Deposits(bank, 3);
        bank.StandIn.Before(beforeTheBalance ? Bank.IsAccount : Bank.IsLook, () => bank.Account.Deposit(7m), nth: beforeTheBalance ? 2 : 1);

        var page = await bank.OnePage();
        var next = await bank.OnePage(page.Position);

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1", "S2", "S3" }));
        Assert.That((page.IsLast, page.Balance, page.Position!.Text), Is.EqualTo((false, (Money?)null, "1:3:3")));
        Assert.That(Bank.Ids(next), Is.EqualTo(new[] { "S4" }));
        Assert.That((next.IsLast, next.Balance), Is.EqualTo((true, Nzd(10m))));
    }

    [TestCase(3)]
    [TestCase(0)]
    public async Task A_write_while_the_page_has_nothing_makes_it_read_again_in_the_same_call(int before)
    {
        var bank = await OpenBank();
        Deposits(bank, before);
        var end = before == 0 ? null : IntakePosition.Of("1:3:3");
        bank.StandIn.Before(Bank.IsLook, () => bank.Account.Deposit(7m));

        var page = await bank.OnePage(end);

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { $"S{before + 1}" }));
        Assert.That((page.IsLast, page.Balance), Is.EqualTo((true, Nzd(before + 7m))));
        Assert.That(bank.StandIn.Requests.Count(Bank.IsJournal), Is.EqualTo(2));
    }

    [Test]
    public async Task After_three_tries_that_did_not_hold_still_it_is_unreachable()
    {
        var bank = await OpenBank();
        Deposits(bank, 3);
        for (var n = 0; n < 4; n++)
        {
            bank.StandIn.AnswerNextWith(200, "{\"totalFilteredRecords\":4,\"pageItems\":[{\"id\":3},{\"id\":4}]}", Bank.IsLook);
        }

        var reason = await bank.Unreachable(IntakePosition.Of("1:3:3"));

        Assert.That(reason, Does.Contain("activity and the balance did not hold still"));
        Assert.That(bank.StandIn.Requests.Count(Bank.IsLook), Is.EqualTo(3));
        Assert.That(bank.StandIn.Requests.Count(Bank.IsJournal), Is.EqualTo(3));
    }

    [Test]
    public async Task A_balance_the_journal_does_not_add_up_to_is_given_and_not_judged()
    {
        var bank = await OpenBank();
        Deposits(bank, 3);
        bank.Account.ShiftBalance(10m);

        var page = await bank.OnePage();

        Assert.That((page.Items.Count, page.IsLast, page.Balance), Is.EqualTo((3, true, Nzd(13m))));
    }

    [TestCase("{\"id\":1,\"savingsProductId\":1,\"currency\":{\"code\":\"NZD\"},\"summary\":{\"accountBalance\":10.005000}}")]
    [TestCase("{\"id\":1,\"savingsProductId\":1,\"currency\":{\"code\":\"XXX\"},\"summary\":{\"accountBalance\":10}}")]
    public async Task A_balance_that_cannot_be_money_is_unreachable(string second)
    {
        var bank = await OpenBank();
        Deposits(bank, 3);
        var reads = 0;
        bank.StandIn.AnswerNextWith(200, second, request => Bank.IsAccount(request) && ++reads == 2);

        Assert.That(await bank.Unreachable(), Does.Contain("GET /savingsaccounts/").And.Contain("unusable"));
    }

    [Test]
    public async Task Fineract_gone_before_the_balance_or_before_the_second_look_is_unreachable()
    {
        var bank = await OpenBank();
        Deposits(bank, 3);

        bank.StandIn.Before(Bank.IsAccount, bank.StandIn.GoAway, nth: 2);
        Assert.That(await bank.Unreachable(), Does.Contain("GET /savingsaccounts/").And.Contain("no answer"));
        bank.StandIn.ComeBack();
        bank.StandIn.Before(Bank.IsLook, bank.StandIn.GoAway);
        Assert.That(await bank.Unreachable(), Does.Contain("GET /journalentries").And.Contain("no answer"));
    }

    [TestCase("{}")]
    [TestCase("{\"pageItems\":[{}]}")]
    public async Task A_second_look_that_cannot_be_read_is_unreachable(string look)
    {
        var bank = await OpenBank();
        Deposits(bank, 3);
        bank.StandIn.AnswerNextWith(200, look, Bank.IsLook);

        Assert.That(await bank.Unreachable(), Does.Contain("GET /journalentries").And.Contain("unusable"));
    }

    private static Money Nzd(decimal amount) => Money.Of(amount, Currency.FromCode("NZD"));

    private static void Deposits(Bank bank, int count)
    {
        for (var n = 0; n < count; n++)
        {
            bank.Account.Deposit(1m);
        }
    }
}
