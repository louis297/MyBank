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
        var first = Bank.Requests.Select((request, index) => (request, index)).Where(item => !item.request.StartsWith("GET ", StringComparison.Ordinal)).ElementAt(before).index;
        Assert.That(Bank.Requests[first - 1], Is.EqualTo(LookOf(step, step.Dated ?? date).Last()), $"{step.Line}: the look comes just before the first write");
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

    /// <summary>Books a date that Fineract holds with one thing changed: nothing is written, and the step and the field are named.</summary>
    private async Task Different(DateOnly date, Step step, Action change, params string[] named)
    {
        Bank.Holds(PlansTo(Input, date));
        Bank.BusinessDate = date;
        change();

        Assert.That(await BookMigration(), Is.EqualTo(Command.Failed));

        foreach (var name in named.Append(step.Reference))
        {
            Assert.That(Error.ToString(), Does.Contain(name));
        }

        Assert.That(WriteRequests, Is.Empty);
    }

    private FakeBank.Account Held(Step step) => Bank.Accounts[step.Account!.Number.ToString()];

    // ---- R10: the rate ----

    [Test]
    public async Task The_change_of_the_rate_is_the_first_write_and_the_accounts_that_are_opened_from_then_on_have_the_new_rate()
    {
        var (date, step) = FirstOf("that changes a rate", step => step.Kind == StepKind.ChangeRate);

        await Books(date, step);

        Assert.That(Bank.Writes[0].Method, Is.EqualTo("PUT"));
        await BooksNothingAgain();

        // The migration bank opens no account on SNZD on that date itself, so the dates up to the next that does are booked too.
        var openings = Banks.StepsOf(Input).Where(item => item.Step.Kind == StepKind.OpenAccount && item.Step.Account!.Product.ShortName == "SNZD").ToList();
        var next = openings.First(item => item.Date >= date).Date;
        for (Bank.BusinessDate = date.AddDays(1); Bank.BusinessDate <= next; Bank.BusinessDate = Bank.BusinessDate.Value.AddDays(1))
        {
            Assert.That(await BookMigration(), Is.EqualTo(Command.Done), Error.ToString());
        }

        Assert.That(openings.Where(item => item.Date == next).Select(item => Held(item.Step).Rate), Is.Not.Empty.And.All.EqualTo(4.38m));
        Assert.That(openings.Where(item => item.Date < date).Select(item => Held(item.Step).Rate), Is.Not.Empty.And.All.EqualTo(3.65m));
    }

    [Test]
    public async Task A_product_with_a_third_rate_is_different()
    {
        var (date, step) = FirstOf("that changes a rate", step => step.Kind == StepKind.ChangeRate);

        await Different(date, step, () => Bank.Rates["SNZD"] = 5m, "SNZD", "nominalAnnualInterestRate", "4.38");
    }

    // ---- R18, R19: tax numbers ----

    [TestCase("a text", ' ')]
    [TestCase("a number spelled with hyphens", '-')]
    public async Task A_tax_number_is_sent_and_found_as_the_plan_has_it(string what, char sign)
    {
        var (date, step) = FirstOf($"that gives {what} as a tax number", step => step.TaxNumber?.Contains(sign) == true);

        await Books(date, step);

        Assert.That(Bank.Customers[step.Customer!.Number].Identifiers.Select(identifier => identifier.Key), Is.EqualTo(new[] { step.TaxNumber }));
        await BooksNothingAgain();
    }

    // ---- R13: closed with interest, and closed with a balance ----

    [Test]
    public async Task A_closing_that_pays_out_reads_its_account_and_leaves_it_closed_and_empty()
    {
        var (date, step) = FirstOf("that pays out and closes", step => step.Kind == StepKind.ClosePaid);

        await Books(date, step);

        Assert.That((Held(step).Status, Held(step).ClosedOn, Held(step).Balance), Is.EqualTo((600, (DateOnly?)date, 0m)));
        await BooksNothingAgain();
    }

    [Test]
    public async Task An_account_that_was_paid_out_and_closed_on_another_date_is_different()
    {
        var (date, step) = FirstOf("that pays out and closes", step => step.Kind == StepKind.ClosePaid);

        await Different(date, step, () => Held(step).ClosedOn = date.AddDays(-1), "timeline.closedOnDate", Text(date));
    }

    [Test]
    public async Task A_posting_of_interest_searches_its_closed_account_and_is_sent_with_no_body()
    {
        var (date, step) = FirstOf("that posts interest to a closed account", step => step.Kind == StepKind.PostInterest);

        await Books(date, step);

        Assert.That(Held(step).Status, Is.EqualTo(600));
        Assert.That(Held(step).Transactions.Where(transaction => transaction.Code == FakeBank.InterestPosting).Select(transaction => transaction.Date), Is.EqualTo(new[] { date }));
        await BooksNothingAgain();
    }

    // ---- R14: blocked ----

    [TestCase("all")]
    [TestCase("debits")]
    [TestCase("credits")]
    public async Task A_block_reads_its_account_and_is_sent_with_the_command_of_its_word(string word)
    {
        var (date, step) = FirstOf($"that blocks {word}", step => step.Block?.Word == word);

        await Books(date, step);

        Assert.That(Held(step).Blocked, Is.EqualTo(word switch { "all" => "block", "debits" => "blockDebit", _ => "blockCredit" }));
        await BooksNothingAgain();
    }

    [Test]
    public async Task An_account_that_is_blocked_for_credits_where_the_plan_blocks_debits_is_different()
    {
        var (date, step) = FirstOf("that blocks debits", step => step.Block == AccountBlock.Debits);

        await Different(date, step, () => Held(step).Blocked = "blockCredit", "subStatus.blockDebit");
    }

    // ---- R15: never activated ----

    [Test]
    public async Task An_account_that_is_applied_for_is_created_and_no_more()
    {
        var (date, step) = FirstOf("that applies for an account", step => step.Kind == StepKind.ApplyAccount);

        await Books(date, step);

        Assert.That((Held(step).Status, Held(step).SubmittedOn, Held(step).ApprovedOn), Is.EqualTo((100, date, (DateOnly?)null)));
        await BooksNothingAgain();
    }

    [Test]
    public async Task An_account_that_the_plan_applies_for_and_Fineract_holds_as_active_is_different()
    {
        var (date, step) = FirstOf("that applies for an account", step => step.Kind == StepKind.ApplyAccount);

        await Different(date, step, () => Held(step).Status = 300, "status.id", "100", "300");
    }

    // ---- R16: undone ----

    [TestCase(StepKind.Deposit)]
    [TestCase(StepKind.Withdrawal)]
    public async Task An_undo_reads_its_transaction_and_is_sent_to_its_route(StepKind undone)
    {
        var (date, step) = FirstOf($"that undoes a {undone}", step => step.Undoes?.Kind == undone);

        await Books(date, step);

        Assert.That(Held(step).Transactions.Where(transaction => transaction.Reversed).Select(transaction => transaction.ExternalId), Is.EqualTo(new[] { step.Undoes!.Reference }));
        await BooksNothingAgain();
    }

    [Test]
    public async Task A_transaction_that_the_plan_undoes_and_that_is_read_with_another_amount_is_different()
    {
        var (date, step) = FirstOf("that undoes a transaction", step => step.Kind == StepKind.Undo);

        await Different(date, step, () => Held(step).Transactions.Single(transaction => transaction.ExternalId == step.Undoes!.Reference).Amount += 1m, "amount", step.Undoes!.Reference);
    }

    // ---- R17: back-dated ----

    [TestCase(StepKind.Deposit)]
    [TestCase(StepKind.Withdrawal)]
    public async Task A_back_dated_transaction_is_searched_for_and_sent_with_its_own_date(StepKind kind)
    {
        var (date, step) = FirstOf($"that is a back-dated {kind}", step => step.Kind == kind && step.Dated is not null && step.Account!.Fate is Fate.BackDated);

        await Books(date, step);

        var held = Held(step).Transactions.Single(transaction => transaction.ExternalId == step.Reference);
        Assert.That((held.Date, held.SubmittedOn), Is.EqualTo((step.Dated!.Value, (DateOnly?)date)));
        await BooksNothingAgain();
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

        await Different(date, step, () => Bank.Customers[step.Customer!.Number].ActivationDate = date, "activationDate", Text(step.Dated!.Value));
    }

    // ---- A run that stops, and R24: the business date before ----

    [Test]
    public async Task A_run_that_stops_after_an_undo_goes_on_with_the_rest_and_sends_no_second_undo()
    {
        var (date, undo) = Banks.StepsOf(Input).First(item => item.Step.Kind == StepKind.Undo && PlanOfMigration(item.Date).Steps[^1] != item.Step);
        var steps = PlanOfMigration(date).Steps;
        var next = steps.SkipWhile(step => step != undo).Skip(1).ToList();
        Bank.Holds(PlansTo(Input, date).SkipLast(1));
        Bank.BusinessDate = date;
        var undone = false;
        Bank.Interfere = sent =>
        {
            var stops = undone;
            undone |= sent.PathAndQuery.EndsWith("command=undo", StringComparison.Ordinal);
            return stops ? FakeBank.Interference.Refused(403, "error.msg.of.the.test") : null;
        };

        Assert.That(await BookMigration(), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(next[0].Reference));
        var sent = Bank.Writes.Count;

        Bank.Interfere = _ => null;
        Assert.That(await BookMigration(), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(WriteRequests.Skip(sent), Is.EqualTo(WritesOf(next)));
        Assert.That(WriteRequests.Skip(sent), Has.None.EqualTo(WriteOf(undo)));
    }

    /// <summary>
    /// A small bank with dirty data one of whose plans ends with a step of a kind, with that plan's date. No plan in
    /// reach ends with a change of a rate: the business of the corporate customers comes after it.
    /// </summary>
    private static (BankInput Input, IReadOnlyList<Plan> Plans) EndingWith(StepKind kind)
    {
        for (var seed = 1; seed <= 400; seed++)
        {
            var input = BankInput.Create(seed, First, 20, dirtyData: true)!;
            var plans = Generator.Plans(input).Take(32).ToList();
            var index = plans.FindIndex(plan => plan.Steps.Count > 0 && plan.Steps[^1].Kind == kind);
            if (index >= 0)
            {
                return (input, plans[..(index + 1)]);
            }
        }

        throw new AssertionException($"No bank of the test has a plan that ends with a step {kind}.");
    }

    [TestCase(StepKind.TaxNumber)]
    [TestCase(StepKind.ApplyAccount)]
    [TestCase(StepKind.Undo)]
    [TestCase(StepKind.Block)]
    [TestCase(StepKind.ClosePaid)]
    [TestCase(StepKind.PostInterest)]
    public async Task The_last_step_of_the_business_date_before_is_looked_at_by_the_look_of_its_kind(StepKind kind)
    {
        var (input, plans) = EndingWith(kind);
        var (date, last) = (plans[^1].Date, plans[^1].Steps[^1]);
        string[] words = [$"seed={input.Seed}", "customers=20", "dirty=yes"];
        Bank.Holds(plans.SkipLast(1));
        Bank.Holds(plans[^1], plans[^1].Steps.Count - 1);
        Bank.BusinessDate = date.AddDays(1);

        Assert.That(await Book(words), Is.EqualTo(Command.Failed), last.Line);
        Assert.That(Error.ToString(), Does.Contain(Text(date)));
        Assert.That(WriteRequests, Is.Empty);

        // The date itself is booked, which is then the one step that lacks, and the next goes on.
        Bank.BusinessDate = date;
        Assert.That(await Book(words), Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(OutputLines, Is.EqualTo(new[] { last.Line }));
        Bank.BusinessDate = date.AddDays(1);
        var sent = Bank.Requests.Count;
        Assert.That(await Book(words), Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests.Skip(sent + Reads.Length).Take(LookOf(last, date).Count()), Is.EqualTo(LookOf(last, date)));
    }
}
