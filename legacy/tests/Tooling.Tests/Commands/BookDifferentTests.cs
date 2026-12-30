namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG3 R27: a different Fineract is refused. The stand-in holds the plan of the business date with one thing
/// changed: <c>book</c> exits with 1, names the step's reference and the field, and sends nothing more.
/// </summary>
public sealed class BookDifferentTests : BookFixture
{
    private Plan _plan = null!;

    [SetUp]
    public void HoldTheFirstPlan()
    {
        _plan = PlanOf(First);
        Bank.Holds([_plan]);
    }

    private Step StepOf(StepKind kind, Func<Step, bool>? also = null) => _plan.Steps.First(step => step.Kind == kind && (also?.Invoke(step) ?? true));

    private FakeBank.Account AccountOf(Step step) => Bank.Accounts[step.Account!.Number.ToString()];

    private FakeBank.Transaction TransactionOf(Step step) =>
        AccountOf(step).Transactions.Single(transaction => transaction.ExternalId == step.Reference);

    private async Task Different(Step step, string field)
    {
        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(step.Reference).And.Contain(field));
        Assert.That(WriteRequests, Is.Empty);
        Assert.That(Output.ToString(), Is.Empty);
    }

    private Step Person => _plan.Steps[3];

    /// <summary>MG6 R22.</summary>
    [Test]
    public async Task A_customer_with_another_tax_number()
    {
        var step = LastOf(_plan, StepKind.TaxNumber);
        Bank.Customers[step.Customer!.Number].Identifiers[0].Key = "49091850";

        await Different(step, "documentKey");
        Assert.That(Error.ToString(), Does.Contain(step.TaxNumber).And.Contain("49091850"));
    }

    [Test]
    public async Task A_customer_with_another_family_name()
    {
        Bank.Customers[Person.Customer!.Number].LastName = "Other";

        await Different(Person, "lastname");
    }

    [Test]
    public async Task A_person_held_as_an_entity()
    {
        var customer = Bank.Customers[Person.Customer!.Number];
        customer.LegalForm = 2;
        customer.FullName = $"{customer.FirstName} {customer.LastName}";
        customer.FirstName = null;
        customer.LastName = null;

        await Different(Person, "legalForm.id");
    }

    [Test]
    public async Task A_customer_that_is_not_active()
    {
        Bank.Customers[Person.Customer!.Number].Active = false;

        await Different(Person, "active");
    }

    [Test]
    public async Task A_customer_activated_on_another_date()
    {
        Bank.Customers[Person.Customer!.Number].ActivationDate = First.AddDays(-1);

        await Different(Person, "activationDate");
    }

    [Test]
    public async Task An_account_under_another_product()
    {
        var opening = StepOf(StepKind.OpenAccount, step => step.Account!.Product.ShortName == "SNZD");
        AccountOf(opening).ProductId = Bank.Products["SUSD"];

        await Different(opening, "savingsProductId");
    }

    [Test]
    public async Task An_account_of_another_customer()
    {
        var opening = StepOf(StepKind.OpenAccount, step => !step.Account!.Corporate);
        AccountOf(opening).ClientId = Bank.Customers["C000001"].Id;

        await Different(opening, "clientId");
    }

    [Test]
    public async Task An_account_that_is_closed_where_the_plan_opens_it()
    {
        var opening = StepOf(StepKind.OpenAccount, step => !step.Account!.Corporate);
        var account = AccountOf(opening);
        account.Status = 600;
        account.ClosedOn = First;

        await Different(opening, "status.id");
    }

    [Test]
    public async Task A_deposit_with_another_amount()
    {
        var deposit = StepOf(StepKind.Deposit);
        TransactionOf(deposit).Amount += 1m;

        await Different(deposit, "amount");
    }

    [Test]
    public async Task A_deposit_held_as_a_withdrawal()
    {
        var deposit = StepOf(StepKind.Deposit);
        TransactionOf(deposit).Code = FakeBank.Withdrawal;

        await Different(deposit, "transactionType.code");
    }

    [Test]
    public async Task A_transaction_that_is_reversed()
    {
        var deposit = StepOf(StepKind.Deposit);
        TransactionOf(deposit).Reversed = true;

        await Different(deposit, "reversed");
    }

    [Test]
    public async Task A_search_that_answers_a_total_of_201_with_200_entries()
    {
        var deposit = StepOf(StepKind.Deposit);
        var account = AccountOf(deposit);
        while (account.Transactions.Count < 200)
        {
            Bank.AddTransaction(account, FakeBank.Deposit, 1m, First, null);
        }

        Bank.SearchTotals[deposit.Account!.Number.ToString()] = 201;

        await Different(deposit, "total");
    }

    [Test]
    public async Task An_amount_held_as_250000_000000_is_as_planned_and_250000_010000_is_different()
    {
        var deposit = StepOf(StepKind.Deposit, step => step.Amount!.Minor == 25_000_000);
        Assert.That(TransactionOf(deposit).Amount, Is.EqualTo(250000m));

        Assert.That(await Book(), Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(OutputLines, Is.EqualTo(new[] { "Nothing was changed." }));

        TransactionOf(deposit).Amount = 250000.01m;
        Output.GetStringBuilder().Clear();
        await Different(deposit, "amount");
        Assert.That(Error.ToString(), Does.Contain("250000.00").And.Contain("250000.010000"));
    }

    [Test]
    public async Task An_active_account_with_money_where_the_plan_closes_it_is_missing_and_Fineracts_refusal_stops_the_run()
    {
        var (date, close) = Banks.StepsOf(BankInput.Default).First(item => item.Step.Kind == StepKind.Close);
        Bank.Customers.Clear();
        Bank.Accounts.Clear();
        Bank.Holds(PlansTo(date.AddDays(-1)));
        var plan = PlanOf(date);
        Bank.Holds(plan, plan.Steps.ToList().IndexOf(close));
        Bank.BusinessDate = date;
        Bank.AddTransaction(AccountOf(close), FakeBank.Deposit, 10m, date.AddDays(-1), null);

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(close.Reference).And.Contain("validation.msg.savingsaccount.close.results.in.balance.not.zero"));
        Assert.That(Bank.Requests[^1], Is.EqualTo(WriteOf(close)));
    }

    [Test]
    public async Task The_missing_steps_before_a_different_one_are_carried_out_and_held()
    {
        Bank.Customers.Clear();
        Bank.Accounts.Clear();
        var steps = _plan.Steps;
        var opening = steps[103];
        var account = opening.Account!.Number;
        var transactions = steps.Where(step => step.Account?.Number == account && step.Kind != StepKind.OpenAccount).ToArray();
        Bank.Holds(_plan, 104);
        var different = transactions[1];
        var code = different.Kind switch
        {
            StepKind.Deposit => FakeBank.Deposit,
            StepKind.Withdrawal => FakeBank.Withdrawal,
            _ => FakeBank.OnHold,
        };
        Bank.AddTransaction(AccountOf(opening), code, FakeBank.Decimal(different.Amount!) + 1m, First, different.Reference);

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(different.Reference).And.Contain("amount"));
        Assert.That(WriteRequests, Is.EqualTo(new[] { WriteOf(transactions[0]) }));
        Assert.That(OutputLines, Is.EqualTo(new[] { transactions[0].Line }));
        Assert.That(TransactionOf(transactions[0]).Amount, Is.EqualTo(FakeBank.Decimal(transactions[0].Amount!)));
    }
}
