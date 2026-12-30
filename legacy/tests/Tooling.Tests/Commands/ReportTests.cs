using System.Globalization;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG5 R1 to R6, R20 to R22: the verb <c>report</c>, the reads in their order, a Fineract that is not quiet, and a
/// report that is refused or fails.
/// </summary>
public sealed class ReportTests : ReportFixture
{
    private const string Quiet = "after an advance and before the next business date is booked";

    private static string Search(long id) => $"GET /savingsaccounts/{id}/transactions/search?offset=0&limit=200&orderBy=id&sortOrder=ASC";

    private FakeBank.Customer NewCustomer(string number, DateOnly on) =>
        Bank.AddCustomer(new FakeBank.Customer { ExternalId = number, LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = on });

    private FakeBank.Account NewAccount(string number, FakeBank.Customer customer, DateOnly on, int status = 300) => Bank.AddAccount(new FakeBank.Account
    {
        ExternalId = number, ClientId = customer.Id, ProductId = Bank.Products["SNZD"], Status = status,
        SubmittedOn = on, ApprovedOn = status >= 200 ? on : null, ActivatedOn = status >= 300 ? on : null,
    });

    /// <summary>Everything the stand-in holds that a report could change, as text.</summary>
    private string HeldByTheStandIn() => string.Join('\n',
        [
            $"{Bank.BusinessDate} {Bank.RunningBalancesTo} {Bank.GlAccounts.ToJsonString()}",
            .. Bank.Customers.Values.Select(customer => $"{customer.Id} {customer.ExternalId} {customer.LegalForm} {customer.Active} {customer.ActivationDate}"),
            .. Bank.Accounts.Values.Select(account => $"{account.Id} {account.ExternalId} {account.Status} {account.ProductId} {account.ClosedOn} {account.BalanceShift} {account.InterestNotPosted}"),
            .. Bank.Accounts.Values.SelectMany(account => account.Transactions).Select(transaction =>
                $"{transaction.Id} {transaction.Code} {transaction.Amount.ToString(CultureInfo.InvariantCulture)} {transaction.Date} {transaction.Reversed} {transaction.ReleaseTransactionId}"),
            .. Bank.Entries.Select(entry => $"{entry.Id} {entry.GlCode} {entry.Date} {entry.Debit} {entry.Amount.ToString(CultureInfo.InvariantCulture)}"),
        ]);

    /// <summary>A report that is refused or failed: it exits with 1 and writes nothing to standard output.</summary>
    private async Task Stopped(params string[] named)
    {
        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Failed), Error.ToString());
        Assert.That(Output.ToString(), Is.Empty);
        foreach (var name in named)
        {
            Assert.That(Error.ToString(), Does.Contain(name));
        }
    }

    [Test]
    public async Task A_report_exits_with_0_and_writes_the_text_of_the_report_and_nothing_else()
    {
        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Error.ToString(), Is.Empty);
        var text = Output.ToString();
        Assert.That(text, Does.StartWith("control-report 2\nas-at 2026-11-10\n").And.EndWith("\ncheck USD trial-balance agrees\n"));
        Assert.That(ReportLines.Select(line => line[..line.IndexOf(' ', StringComparison.Ordinal)]).Distinct(), Is.EqualTo(new[]
        {
            "control-report", "as-at", "customers", "customer-numbers", "tax-numbers", "accounts", "account-numbers", "transactions",
            "sum", "balances", "on-hold", "interest-not-posted", "interest-as-at", "gl", "trial-balance", "check",
        }));
    }

    [Test]
    public async Task The_handler_saw_the_requests_of_R5_in_their_order()
    {
        await Report();

        var ids = Bank.GlAccounts.ToDictionary(account => (string)account!["glCode"]!, account => (long)account!["id"]!);
        Assert.That(Bank.Requests, Is.EqualTo((string[])
        [
            "GET /businessdate",
            "GET /journalentries?fromDate=2026-11-11&dateFormat=yyyy-MM-dd&locale=en&limit=1",
            "GET /glaccounts",
            "GET /savingsproducts",
            Page("clients", 0),
            .. Bank.Customers.Values.OrderBy(customer => customer.Id).Select(customer => $"GET /clients/{customer.Id}/identifiers"),
            Page("savingsaccounts", 0),
            .. Bank.Accounts.Values.OrderBy(account => account.Id).Select(account => Search(account.Id)),
            "GET /runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate=2026-11-10&genericResultSet=false",
            .. ReferenceData.GlAccounts.SelectMany(account => LatestReads(ids[account.Code], account.Code)),
        ]), Error.ToString());
    }

    [Test]
    public async Task After_open_the_report_is_as_at_the_day_before_the_first_business_date_and_has_the_37_lines_of_an_empty_report()
    {
        Bank.Customers.Clear();
        Bank.Accounts.Clear();
        Bank.BusinessDate = First;

        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(ReportLines, Has.Length.EqualTo(37));
        Assert.That(ReportLines[1], Is.EqualTo("as-at 2026-10-31"));
        Assert.That(LinesOf("customer-numbers"), Is.EqualTo(new[] { "customer-numbers 0 e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855" }));
    }

    [Test]
    public async Task A_Fineract_with_no_business_date_is_refused_names_open_and_is_sent_nothing_after_the_business_date()
    {
        Bank.BusinessDate = null;

        await Stopped("open");

        Assert.That(Bank.Requests, Is.EqualTo(new[] { "GET /businessdate" }));
    }

    [Test]
    public async Task When_the_plan_of_the_open_date_is_booked_the_report_is_refused()
    {
        Bank.Holds([PlanOf(Open)]);

        await Stopped(Quiet, "journal entry", "2026-11-11");
    }

    [Test]
    public async Task A_customer_activated_on_the_open_date_with_no_account_makes_the_report_refused()
    {
        NewCustomer("C900001", Open);

        await Stopped(Quiet, "C900001", "2026-11-11");
    }

    [Test]
    public async Task An_account_submitted_on_the_open_date_with_no_transaction_makes_the_report_refused()
    {
        NewAccount("99-0009-0000001-000", NewCustomer("C900001", First), Open, status: 100);

        await Stopped(Quiet, "99-0009-0000001-000", "2026-11-11");
    }

    [Test]
    public async Task One_hold_dated_the_open_date_with_no_journal_entry_makes_the_report_refused()
    {
        var account = Bank.Accounts.Values.Where(held => held.Status == 300).OrderBy(held => held.Id).First();
        Bank.AddTransaction(account, FakeBank.OnHold, 10m, Open, "TEST-HOLD");

        await Stopped(Quiet, account.ExternalId, "2026-11-11");
    }

    [Test]
    public async Task One_journal_entry_dated_the_open_date_with_no_transaction_makes_the_report_refused()
    {
        Bank.AddJournalEntry("1010-NZD", Open, debit: true, 10m);

        await Stopped(Quiet, "journal entry", "2026-11-11");
    }

    [Test]
    public async Task A_transaction_dated_D_that_was_submitted_on_the_open_date_does_not_make_the_report_refused()
    {
        var account = Bank.Accounts.Values.Where(held => held.Status == 300).OrderBy(held => held.Id).First();
        Bank.AddTransaction(account, FakeBank.Deposit, 10m, Tenth, "TEST-BACK-DATED").SubmittedOn = Open;
        Bank.RunJob();

        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
    }

    [Test]
    public async Task When_the_search_of_the_fortieth_account_gets_no_response_the_report_names_it_and_sends_nothing_after_it()
    {
        var fortieth = Search(Bank.Accounts.Values.OrderBy(account => account.Id).ElementAt(39).Id);
        Bank.InterfereRead = sent => $"GET {FakeBank.Below(sent)}" == fortieth ? FakeBank.Interference.NoResponse(takesEffect: false) : null;

        await Stopped(fortieth[4..]);

        Assert.That(Bank.Requests[^1], Is.EqualTo(fortieth));
    }

    [Test]
    public async Task When_Fineracts_report_is_refused_the_refusal_names_the_report_and_the_error_code()
    {
        Bank.InterfereRead = sent => FakeBank.Below(sent).StartsWith("/runreports/", StringComparison.Ordinal)
            ? FakeBank.Interference.Refused(404, "error.msg.resource.not.found", "error.msg.report.name.not.found")
            : null;

        await Stopped("Trial Balance Table", "error.msg.resource.not.found");

        Assert.That(Bank.Requests[^1], Does.StartWith("GET /runreports/"));
    }

    [Test]
    public async Task After_a_report_the_stand_in_holds_what_it_held_before()
    {
        var before = HeldByTheStandIn();

        await Report();

        Assert.That(HeldByTheStandIn(), Is.EqualTo(before));
    }

    [Test]
    public async Task A_bank_of_the_tests_own_making_with_no_step_of_any_plan_is_counted_and_its_checks_agree()
    {
        Bank.Customers.Clear();
        Bank.Accounts.Clear();
        var anna = NewCustomer("X-1", First);
        var corporate = Bank.AddCustomer(new FakeBank.Customer { ExternalId = "X-2", LegalForm = 2, FullName = "Kahu Ltd", ActivationDate = First });
        var savings = NewAccount("X-1-A", anna, First);
        var usd = Bank.AddAccount(new FakeBank.Account
        {
            ExternalId = "X-2-A", ClientId = corporate.Id, ProductId = Bank.Products["CUSD"], Status = 300, SubmittedOn = First, ApprovedOn = First, ActivatedOn = First,
        });
        NewAccount("X-1-B", anna, First);
        Bank.AddTransaction(savings, FakeBank.Deposit, 120.50m, First, null);
        Bank.AddTransaction(savings, FakeBank.Withdrawal, 20.25m, Tenth, null);
        Bank.AddTransaction(usd, FakeBank.Deposit, 1000m, Tenth, null);
        Bank.RunJob();

        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(LinesOf("customers"), Is.EqualTo(new[] { "customers entity active 1", "customers person active 1" }));
        Assert.That(LinesOf("accounts"), Is.EqualTo(new[] { "accounts CUSD USD active 1", "accounts SNZD NZD active 2" }));
        Assert.That(LinesOf("sum"), Is.EqualTo(new[] { "sum NZD deposit 1 120.50", "sum NZD withdrawal 1 20.25", "sum USD deposit 1 1000.00" }));
        Assert.That(LinesOf("balances"), Is.EqualTo(new[] { "balances NZD 2 100.25", "balances USD 1 1000.00" }));
        Assert.That(LinesOf("check"), Has.All.EndWith(" agrees"));
        Assert.That(LinesOf("check").Count(), Is.EqualTo(8));
    }

    [Test]
    public async Task With_report_extra_the_command_exits_with_2_sends_nothing_and_the_usage_names_report()
    {
        var exit = await Run("report", "extra");

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Network.Sent, Is.Empty);
        Assert.That(Error.ToString(), Does.Contain("extra").And.Contain("| report |"));
    }

    [Test]
    public async Task When_the_handler_fails_to_connect_report_exits_with_1_and_names_start()
    {
        Bank.InterfereRead = _ => FakeBank.Interference.NoResponse(takesEffect: false);

        await Stopped("start");
    }

    [Test]
    public async Task When_the_password_store_has_no_api_password_report_exits_with_1_names_start_and_makes_no_store()
    {
        File.Delete(StorePath);

        await Stopped("start", "api password");

        Assert.That(File.Exists(StorePath), Is.False);
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_Fineract_answers_401_report_exits_with_1()
    {
        Bank.InterfereRead = _ => new FakeBank.Interference(CannedHandler.CannedResponse(401, "authentication-refused"), false);

        await Stopped("401");
    }
}
