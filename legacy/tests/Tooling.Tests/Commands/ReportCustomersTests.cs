namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG5 R3, R5, R6, R8, R9: the date the report is as at, the lists of customers and of accounts and their pages, the
/// counts, and the two lines of numbers.
/// </summary>
public sealed class ReportCustomersTests : ReportFixture
{
    private static IEnumerable<string> ExpectedCustomers =>
        Counted("customers", PlannedCustomers.Select(customer => $"{(customer.Kind == CustomerKind.Entity ? "entity" : "person")} active"));

    private static IEnumerable<string> ExpectedAccounts =>
        Counted("accounts", PlannedAccounts.Select(held => $"{held.Account.Product.ShortName} {held.Account.Currency.Code} {(held.Closed ? "closed" : "active")}"));

    private FakeBank.Customer AddCustomer(string number, bool hasNumber = true) =>
        Bank.AddCustomer(new FakeBank.Customer { ExternalId = number, HasExternalId = hasNumber, LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = First });

    private FakeBank.Account AddAccount(string number, FakeBank.Customer customer, bool hasNumber = true, int status = 300) =>
        Bank.AddAccount(new FakeBank.Account
        {
            ExternalId = number, HasExternalId = hasNumber, ClientId = customer.Id, ProductId = Bank.Products["SNZD"], Status = status,
            SubmittedOn = First, ApprovedOn = status >= 200 ? First : null, ActivatedOn = status >= 300 ? First : null,
        });

    [Test]
    public async Task The_customers_and_accounts_lines_are_what_the_plans_give()
    {
        await Report();

        Assert.That(LinesOf("customers"), Is.EqualTo(ExpectedCustomers), Error.ToString());
        Assert.That(LinesOf("customers"), Has.Member("customers entity active 3"));
        Assert.That(LinesOf("accounts"), Is.EqualTo(ExpectedAccounts));
        Assert.That(PlannedAccounts.Where(held => held.Closed), Is.Not.Empty);
    }

    [Test]
    public async Task The_report_is_as_at_the_close_of_business_date()
    {
        await Report();

        Assert.That(ReportLines.Take(2), Is.EqualTo(new[] { "control-report 2", "as-at 2026-11-10" }), Error.ToString());
    }

    [Test]
    public async Task The_lines_of_numbers_hold_the_counts_and_the_SHA_256_of_the_numbers_of_the_plans()
    {
        AddAccount("TEST-NO-NUMBER-ACCOUNT", AddCustomer("TEST-NO-NUMBER", hasNumber: false), hasNumber: false);

        await Report();

        var customers = Digest.Of(PlannedCustomers.Select(customer => customer.Number));
        var accounts = Digest.Of(PlannedAccounts.Select(held => held.Account.Number.ToString()));
        Assert.That(LinesOf("customer-numbers"), Is.EqualTo(new[] { $"customer-numbers {customers.Count} {customers.Sha256}" }), Error.ToString());
        Assert.That(LinesOf("account-numbers"), Is.EqualTo(new[] { $"account-numbers {accounts.Count} {accounts.Sha256}" }));
        var persons = PlannedCustomers.Count(customer => customer.Kind == CustomerKind.Person);
        Assert.That(LinesOf("customers"), Has.Member($"customers person active {persons + 1}"));
        var savings = PlannedAccounts.Count(held => held.Account.Product.ShortName == "SNZD" && !held.Closed);
        Assert.That(LinesOf("accounts"), Has.Member($"accounts SNZD NZD active {savings + 1}"));
    }

    [Test]
    public async Task A_customer_with_no_legal_form_is_counted_under_none_and_an_account_not_approved_under_its_state()
    {
        var customer = AddCustomer("TEST-NO-FORM");
        customer.LegalForm = 0;
        AddAccount("TEST-SUBMITTED", customer, status: 100);

        await Report();

        Assert.That(LinesOf("customers"), Has.Member("customers none active 1"), Error.ToString());
        Assert.That(LinesOf("accounts"), Has.Member("accounts SNZD NZD submitted.and.pending.approval 1"));
    }

    [Test]
    public async Task With_450_customers_and_450_accounts_each_list_is_read_in_three_pages()
    {
        var customer = AddCustomer("TEST-0");
        for (var i = 1; i < 450; i++)
        {
            AddCustomer($"TEST-{i}");
        }

        for (var i = 0; i < 450; i++)
        {
            AddAccount($"TEST-ACCOUNT-{i}", customer);
        }

        await Report();

        Assert.That(Bank.Requests.Where(request => request.StartsWith("GET /clients?", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            Page("clients", 0), Page("clients", 200), Page("clients", 400),
        }), Error.ToString());
        Assert.That(Bank.Requests.Where(request => request.StartsWith("GET /savingsaccounts?", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            Page("savingsaccounts", 0), Page("savingsaccounts", 200), Page("savingsaccounts", 400),
        }));
        Assert.That(LinesOf("customers"), Has.Member($"customers person active {PlannedCustomers.Count(planned => planned.Kind == CustomerKind.Person) + 450}"));
    }

    [Test]
    public async Task A_total_that_changes_between_two_pages_is_a_failure_that_says_Fineract_was_written_to_while_it_was_read()
    {
        for (var i = 0; i < 250; i++)
        {
            AddCustomer($"TEST-{i}");
        }

        Bank.AfterRead = sent =>
        {
            if (FakeBank.Below(sent) == Page("clients", 0)[4..])
            {
                AddCustomer("TEST-WRITTEN-WHILE-READ");
            }
        };

        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("written to while it was read"));
        Assert.That(Output.ToString(), Is.Empty);
    }

    [Test]
    public async Task The_short_name_of_a_product_comes_from_the_list_of_products()
    {
        var ids = new Dictionary<string, long> { ["SNZD"] = 94, ["SUSD"] = 93, ["CNZD"] = 92, ["CUSD"] = 91 };
        var byOld = Bank.Products.ToDictionary(product => product.Value, product => ids[product.Key]);
        foreach (var account in Bank.Accounts.Values)
        {
            account.ProductId = byOld[account.ProductId];
        }

        foreach (var (name, id) in ids)
        {
            Bank.Products[name] = id;
        }

        await Report();

        Assert.That(LinesOf("accounts"), Is.EqualTo(ExpectedAccounts), Error.ToString());
        Assert.That(Bank.Requests, Has.Member("GET /savingsproducts"));
    }
}
