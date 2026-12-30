using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// MG6 R22 to R24: booking the steps that dirty data adds. Each test starts from a stand-in that holds every plan of
/// the migration bank before a business date on which the step in hand occurs.
/// </summary>
public sealed class BookDirtyTests : BookFixture
{
    private static readonly BankInput Input = BankInput.Migration;

    private Task<int> BookMigration() => Book("migration");

    private static Plan PlanOfMigration(DateOnly date) => Banks.PlansOf(Input).Single(plan => plan.Date == date);

    /// <summary>The first step of the migration bank that is as asked, with the date of its plan.</summary>
    private static (DateOnly Date, Step Step) FirstOf(string what, Func<Step, bool> asked)
    {
        var found = Banks.StepsOf(Input).FirstOrDefault(item => asked(item.Step));
        Assert.That(found.Step, Is.Not.Null, $"the migration bank has no step {what}");
        return found;
    }

    /// <summary>
    /// Books the date of a step on a stand-in that holds every plan before it. The writes are those of the plan, in its
    /// order, and the bodies of the step's own are those of the spec.
    /// </summary>
    private async Task<IReadOnlyList<SentRequest>> Books(DateOnly date, Step step)
    {
        Bank.Holds(PlansTo(Input, date).SkipLast(1));
        Bank.BusinessDate = date;

        Assert.That(await BookMigration(), Is.EqualTo(Command.Done), Error.ToString());

        var plan = PlanOfMigration(date);
        Assert.That(WriteRequests, Is.EqualTo(WritesOf(plan.Steps)));
        Assert.That(OutputLines, Is.EqualTo(plan.Steps.Select(planned => planned.Line)));
        var before = WritesOf(plan.Steps.TakeWhile(planned => planned.Reference != step.Reference)).Count();
        var writes = Bank.Writes.Skip(before).Take(WritesOf([step]).Count()).ToList();
        Assert.That(writes.Select(Body), Is.EqualTo(BodiesOf(step, date)).Using<JsonNode>(JsonNode.DeepEquals), step.Line);
        return writes;
    }

    /// <summary>A second booking of the same date sends reads alone.</summary>
    private async Task BooksNothingAgain()
    {
        var sent = Bank.Requests.Count;

        Assert.That(await BookMigration(), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(Bank.Requests.Skip(sent).Where(request => !request.StartsWith("GET ", StringComparison.Ordinal)), Is.Empty);
        Assert.That(OutputLines[^1], Is.EqualTo("Nothing was changed."));
    }

    // ---- R23: dated steps ----

    [Test]
    public async Task A_dated_customer_account_and_deposit_are_sent_with_their_own_date_and_found_by_it()
    {
        var (date, account) = FirstOf("that opens a dated account", step => step.Kind == StepKind.OpenAccount && step.Dated is not null);
        var day = account.Dated!.Value;
        var customer = PlanOfMigration(date).Steps.Single(step => step.Kind == StepKind.OpenCustomer && step.Customer!.Number == account.Account!.Customer.Number);
        var deposit = PlanOfMigration(date).Steps.Single(step => step.Kind == StepKind.Deposit && step.Account?.Number == account.Account!.Number);

        await Books(date, account);

        var sent = Bank.Writes.Where(write => write.Body!.Contains($"\"{Text(day)}\"", StringComparison.Ordinal)).Select(Body).ToList();
        Assert.That(sent, Is.SupersetOf(BodiesOf(customer, date).Concat(BodiesOf(account, date)).Concat(BodiesOf(deposit, date))).Using<JsonNode>(JsonNode.DeepEquals));
        Assert.That(Bank.Customers[customer.Customer!.Number].ActivationDate, Is.EqualTo(day));
        var held = Bank.Accounts[account.Account!.Number.ToString()];
        Assert.That((held.SubmittedOn, held.ApprovedOn, held.ActivatedOn), Is.EqualTo((day, (DateOnly?)day, (DateOnly?)day)));
        Assert.That(held.Transactions.Select(transaction => (transaction.Date, transaction.SubmittedOn)), Is.EqualTo(new[] { (day, (DateOnly?)date) }));

        await BooksNothingAgain();

        Assert.That(Bank.Requests, Does.Contain($"GET {Search(Account(deposit), day)}"));
        Assert.That(Bank.Requests, Does.Not.Contain($"GET {Search(Account(deposit), date)}"));
    }

    [Test]
    public async Task A_dated_customer_that_Fineract_holds_with_the_business_date_is_different()
    {
        var (date, step) = FirstOf("that opens a dated customer", step => step.Kind == StepKind.OpenCustomer && step.Dated is not null);
        Bank.Holds(PlansTo(Input, date));
        Bank.Customers[step.Customer!.Number].ActivationDate = date;

        Assert.That(await BookMigration(), Is.EqualTo(Command.Failed));

        Assert.That(Error.ToString(), Does.Contain(step.Reference).And.Contain("activationDate").And.Contain(Text(step.Dated!.Value)));
        Assert.That(WriteRequests, Is.Empty);
    }
}
