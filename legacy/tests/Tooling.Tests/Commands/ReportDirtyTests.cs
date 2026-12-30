namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// MG6 R33 to R37: the control report of a bank that is not clean: tax numbers, blocked accounts, balances with a
/// fraction or below zero, and back-dated entries.
/// </summary>
public sealed class ReportDirtyTests : ReportFixture
{
    private FakeBank.Account Active(int index) =>
        Bank.Accounts.Values.Where(account => account.Status == 300 && account.ProductId == Bank.Products["SNZD"] && account.Balance > 100m).OrderBy(account => account.Id).ElementAt(index);

    [Test]
    public async Task Tax_numbers_counts_the_customers_with_an_identifier_of_the_type_IRD_number_whatever_its_text()
    {
        Bank.Customers.Clear();
        Bank.Accounts.Clear();
        foreach (var (number, type, key) in new[] { ("X-1", "IRD number", "49091850"), ("X-2", "IRD number", "applied for X-2"), ("X-3", "Passport", "L123456") })
        {
            var customer = Bank.AddCustomer(new FakeBank.Customer { ExternalId = number, LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = First });
            Bank.AddIdentifier(customer, type, key);
        }

        Assert.That(await Report(), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(LinesOf("tax-numbers"), Is.EqualTo(new[] { "tax-numbers 2" }));
        var requests = Bank.Requests.ToList();
        var customers = Bank.Customers.Values.Select(customer => $"GET /clients/{customer.Id}/identifiers").ToList();
        Assert.That(requests.Skip(requests.IndexOf(Page("clients", 0)) + 1).Take(4), Is.EqualTo(customers.Append(Page("savingsaccounts", 0))));
    }

    [Test]
    public async Task The_accounts_that_are_blocked_are_counted_by_what_is_blocked_after_the_lines_of_accounts()
    {
        (Active(0).Blocked, Active(1).Blocked, Active(2).Blocked) = ("blockDebit", "block", "blockDebit");

        Assert.That(await Report(), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(LinesOf("blocked"), Is.EqualTo(new[] { "blocked block 1", "blocked blockDebit 2" }));
        var after = Array.IndexOf(ReportLines, "blocked block 1");
        Assert.That(ReportLines[after - 1], Does.StartWith("accounts "));
        Assert.That(ReportLines[after + 2], Does.StartWith("account-numbers "));
    }

    [Test]
    public async Task With_no_account_blocked_there_is_no_such_line()
    {
        await Report();

        Assert.That(ReportLines, Is.Not.Empty);
        Assert.That(LinesOf("blocked"), Is.Empty);
    }

    [Test]
    public async Task A_deposit_dated_earlier_and_booked_last_leaves_the_running_balances_in_agreement()
    {
        Bank.AddTransaction(Active(0), FakeBank.Deposit, 75.25m, new DateOnly(2026, 11, 5), "TEST-BACK-DATED").SubmittedOn = Tenth;
        Bank.RunJob();

        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(LinesOf("check"), Has.Member("check NZD running-balances agrees"));
        Assert.That(Bank.Entries.Last(entry => entry.GlCode == "2010-NZD").Date, Is.EqualTo(new DateOnly(2026, 11, 5)), "the entry with the highest id is the back-dated one");
    }

    [Test]
    public async Task The_report_of_the_migration_bank_differs_in_deposits_and_movements_by_what_corrupt_wrote_and_agrees_in_the_rest()
    {
        var closed = new DateOnly(2026, 12, 5);
        TestInterest.Clear();
        Bank.Customers.Clear();
        Bank.Accounts.Clear();
        Bank.Holds(PlansTo(BankInput.Migration, closed));
        Bank.BusinessDate = closed.AddDays(1);
        Bank.RunJob();
        Docker.Respond = call => Bank.Psql(call.Arguments[^1]);
        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Done), Error.ToString());
        Output.GetStringBuilder().Clear();

        var exit = await Report();

        Assert.That(exit, Is.EqualTo(3), Error.ToString());
        var states = ImpossibleState.Of(BankInput.Migration, closed);
        foreach (var currency in new[] { "NZD", "USD" })
        {
            var written = Bank.Accounts.Values.Where(account => account.WrittenBalance is not null && CurrencyOf(account) == currency).ToList();
            Assert.That(written, Has.Count.EqualTo(states.Count(state => state.Account.Currency.Code == currency)));
            var checks = LinesOf("check").Where(line => line.StartsWith($"check {currency} ", StringComparison.Ordinal)).Select(line => line.Split(' ')).ToDictionary(line => line[2]);
            Assert.That((checks["trial-balance"][3], checks["running-balances"][3]), Is.EqualTo(("agrees", "agrees")));
            Assert.That((checks["deposits"][3], checks["movements"][3]), Is.EqualTo(written.Count > 0 ? ("differs", "differs") : ("agrees", "agrees")));
            if (written.Count > 0)
            {
                static decimal Read(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
                var gone = written.Sum(account => account.Balance - account.WrittenBalance!.Value);
                Assert.That(Read(checks["deposits"][5]) - Read(checks["deposits"][4]), Is.EqualTo(gone));
                Assert.That(Read(checks["movements"][4]) - Read(checks["movements"][5]), Is.EqualTo(gone));
            }
        }
    }
}
