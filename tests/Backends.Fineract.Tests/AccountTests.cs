using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R12, R13 and R24: the account, its control account, and the answers when one cannot be read.</summary>
public sealed class AccountTests : AdapterFixture
{
    private const string EmptyJournal = "{\"totalFilteredRecords\":0,\"pageItems\":[]}";

    [Test]
    public async Task The_canned_account_and_product_lead_to_the_journal_of_the_account_on_the_control_account()
    {
        Handler.ThenCanned(200, Canned.Account).ThenCanned(200, Canned.Product).Then(200, EmptyJournal)
            .ThenCanned(200, Canned.Account).Then(200, EmptyJournal);

        await CannedBackend().ActivityAfter(AccountNumber.Of(Number), null, CancellationToken.None);

        Assert.That(Handler.Sent.Select(request => request.Url["http://fineract.test/api/v1".Length..]).Take(3), Is.EqualTo(new[]
        {
            "/savingsaccounts/external-id/99-0001-0000002-000",
            "/savingsproducts/3",
            "/journalentries?savingsId=1&glAccountId=3&orderBy=id&sortOrder=ASC&offset=0&limit=200&transactionDetails=true",
        }));
    }

    [Test]
    public async Task An_account_number_that_no_account_has_is_an_unknown_account()
    {
        Handler.ThenCanned(404, Canned.UnknownAccount);

        var answer = await CannedBackend().ActivityAfter(AccountNumber.Of("99-0001-0099999-000"), null, CancellationToken.None);

        Assert.That(answer, Is.EqualTo(new ActivityAnswer.UnknownAccount()));
        Assert.That(Handler.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task The_control_account_is_the_one_the_product_names()
    {
        var bank = await OpenBank();
        var other = bank.StandIn.AddAccount("99-0001-0000010-000", bank.StandIn.AddProduct("OTHER", "NZD", 2, controlAccountId: 11));
        other.Deposit(1m);

        var page = await bank.OnePage(account: other);

        Assert.That(page.Items, Has.Count.EqualTo(1));
        Assert.That(bank.StandIn.Requests.First(Bank.IsJournal).Parameter("glAccountId"), Is.EqualTo("11"));
    }

    [Test]
    public async Task A_product_that_names_no_control_account_is_unreachable()
    {
        var bank = await OpenBank();
        var bare = bank.StandIn.AddAccount("99-0001-0000010-000", bank.StandIn.AddProduct("BARE", "NZD", 2, controlAccountId: null));

        var answer = await bank.Ask(account: bare);

        Assert.That((answer as ActivityAnswer.Unreachable)?.Reason, Does.Contain("GET /savingsproducts/").And.Contain("unusable").And.Contain("control account"));
    }

    [TestCase("{\"savingsProductId\":1,\"currency\":{\"code\":\"NZD\"},\"summary\":{\"accountBalance\":0}}")]
    [TestCase("{\"id\":1,\"currency\":{\"code\":\"NZD\"},\"summary\":{\"accountBalance\":0}}")]
    [TestCase("{\"id\":1,\"savingsProductId\":1,\"summary\":{\"accountBalance\":0}}")]
    [TestCase("{\"id\":1,\"savingsProductId\":1,\"currency\":{\"code\":\"NZD\"}}")]
    [TestCase("{\"id\":1,\"savingsProductId\":1,\"currency\":{\"code\":\"NZD\"},\"summary\":{\"accountBalance\":\"0\"}}")]
    [TestCase("{\"id\":1,\"savingsProductId\":1,\"currency\":{\"code\":\"NZD\"},\"summary\":{\"accountBalance\":10.005000}}")]
    [TestCase("{\"id\":1,\"savingsProductId\":1,\"currency\":{\"code\":\"XXX\"},\"summary\":{\"accountBalance\":0}}")]
    [TestCase("[]")]
    public async Task An_account_that_lacks_what_the_adapter_reads_is_unusable(string body)
    {
        var bank = await OpenBank();
        bank.StandIn.AnswerNextWith(200, body, Bank.IsAccount);

        Assert.That(await bank.Unreachable(), Does.Contain("GET /savingsaccounts/external-id/99-0001-0000002-000").And.Contain("unusable"));
    }

    [Test]
    public async Task A_closed_account_has_its_history_and_a_balance()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(5m);
        bank.Account.Withdraw(5m);
        bank.Account.Close();

        var page = await bank.Page();

        Assert.That(page.Items, Has.Count.EqualTo(2));
        Assert.That(page.Balance, Is.EqualTo(Money.Zero(Currency.FromCode("NZD"))));
    }

    [Test]
    public async Task Fineract_gone_before_a_read_is_unreachable()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(5m);

        foreach (var (which, path) in new (Func<FineractStandIn.StandInRequest, bool>, string)[]
                 {
                     (Bank.IsAccount, "GET /savingsaccounts/external-id/99-0001-0000002-000"), (Bank.IsProduct, "GET /savingsproducts/1"), (Bank.IsJournal, "GET /journalentries"),
                 })
        {
            bank.StandIn.Before(which, bank.StandIn.GoAway);
            Assert.That(await bank.Unreachable(), Does.Contain(path).And.Contain("no answer"));
            bank.StandIn.ComeBack();
        }
    }

    [Test]
    public async Task The_error_code_of_an_unknown_account_is_unreachable_when_the_product_or_the_journal_was_read()
    {
        var bank = await OpenBank();
        foreach (var which in new Func<FineractStandIn.StandInRequest, bool>[] { Bank.IsProduct, Bank.IsJournal })
        {
            bank.StandIn.AnswerNextWith(404, Canned.Text(Canned.UnknownAccount), which);
            Assert.That(await bank.Unreachable(), Does.Contain("404").And.Contain("error.msg.resource.not.found"));
        }
    }

    [Test]
    public async Task Another_refusal_of_the_account_is_unreachable()
    {
        var bank = await OpenBank();
        bank.StandIn.AnswerNextWith(403, "{\"userMessageGlobalisationCode\":\"error.msg.not.authorized\"}", Bank.IsAccount);

        Assert.That(await bank.Unreachable(), Does.Contain("403").And.Contain("error.msg.not.authorized"));
    }
}
