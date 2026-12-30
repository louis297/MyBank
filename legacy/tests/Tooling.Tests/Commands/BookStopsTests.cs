namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG3 R28 to R30: a run that stops, a run that goes on from where another stopped, and a second run.</summary>
public sealed class BookStopsTests : BookFixture
{
    /// <summary>The first step of the first plan that is a transaction of that kind.</summary>
    private static (int Index, Step Step) FirstOf(StepKind kind)
    {
        var steps = PlanOf(First).Steps;
        var index = steps.ToList().FindIndex(step => step.Kind == kind);
        return (index, steps[index]);
    }

    /// <summary>Fineract holds every step of the plan, and each once.</summary>
    private void HoldsEveryStepOnce(Plan plan)
    {
        foreach (var step in plan.Steps)
        {
            switch (step.Kind)
            {
                case StepKind.OpenCustomer:
                    Assert.That(Bank.Customers, Does.ContainKey(step.Customer!.Number));
                    break;
                case StepKind.OpenAccount:
                    Assert.That(Bank.Accounts[step.Account!.Number.ToString()].Status, Is.EqualTo(300));
                    break;
                case StepKind.Close:
                    Assert.That(Bank.Accounts[step.Account!.Number.ToString()].Status, Is.EqualTo(600));
                    break;
                case StepKind.TaxNumber:
                    Assert.That(Bank.Customers[step.Customer!.Number].Identifiers.Select(identifier => identifier.Key), Is.EqualTo(new[] { step.TaxNumber }));
                    break;
                default:
                    var held = Bank.Accounts.Values.SelectMany(account => account.Transactions).Count(transaction => transaction.ExternalId == step.Reference);
                    Assert.That(held, Is.EqualTo(1), step.Reference);
                    break;
            }
        }
    }

    [Test]
    public async Task A_second_book_sends_only_reads_and_writes_that_nothing_was_changed()
    {
        var date = First.AddDays(1);
        Bank.Holds(PlansTo(date));
        Bank.BusinessDate = date;

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WriteRequests, Is.Empty);
        Assert.That(OutputLines, Is.EqualTo(new[] { "Nothing was changed." }));
    }

    [Test]
    public async Task A_second_book_writes_nothing_when_the_last_account_of_the_date_before_has_business_on_the_date()
    {
        // R23 looks at the last step of the date before; that look must not stand in for the search of the date.
        var plans = Banks.PlansOf(BankInput.Default).TakeWhile(plan => plan.Date <= First.AddDays(40)).ToList();
        var date = plans.Skip(1).Select((plan, index) => (plan, before: plans[index]))
            .First(pair => pair.before.Steps.Count > 0
                && pair.before.Steps[^1].Account is { } last
                && pair.plan.Steps.Any(step => step.Account?.Number == last.Number
                    && step.Kind is StepKind.Deposit or StepKind.Withdrawal or StepKind.Hold or StepKind.Release))
            .plan.Date;
        Bank.Holds(PlansTo(date));
        Bank.BusinessDate = date;

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WriteRequests, Is.Empty);
        Assert.That(OutputLines, Is.EqualTo(new[] { "Nothing was changed." }));
    }

    [Test]
    public async Task Partly_booked_book_writes_the_remaining_steps_only_in_the_order_of_the_plan()
    {
        var plan = PlanOf(First);
        var steps = plan.Steps;
        var corporate = steps[103].Account!.Number;
        var transactions = steps.Select((step, index) => (step, index))
            .Where(item => item.step.Account?.Number == corporate && item.step.Kind != StepKind.OpenAccount).ToArray();
        Assert.That(transactions, Has.Length.GreaterThanOrEqualTo(2));
        var held = transactions[1].index;
        Bank.Holds(plan, held);

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WriteRequests, Is.EqualTo(WritesOf(steps.Skip(held))));
        Assert.That(OutputLines, Is.EqualTo(steps.Skip(held).Select(step => step.Line)));
        HoldsEveryStepOnce(plan);
    }

    [Test]
    public async Task An_account_opened_in_part_gets_only_the_requests_it_still_lacks()
    {
        var plan = PlanOf(First);
        Bank.Holds([plan]);
        var submitted = plan.Steps.First(step => step.Kind == StepKind.OpenAccount && !step.Account!.Corporate);
        var approved = plan.Steps.Last(step => step.Kind == StepKind.OpenAccount && !step.Account!.Corporate);
        foreach (var (step, status) in new[] { (submitted, 100), (approved, 200) })
        {
            var account = Bank.Accounts[step.Account!.Number.ToString()];
            account.Status = status;
            account.ApprovedOn = status == 200 ? First : null;
            account.ActivatedOn = null;
            account.Transactions.Clear();
        }

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(WriteRequests, Has.None.EqualTo("POST /savingsaccounts"));
        Assert.That(WriteRequests.Where(write => write.Contains(submitted.Account!.Number.ToString(), StringComparison.Ordinal) && write.Contains("command=a", StringComparison.Ordinal)),
            Is.EqualTo(new[] { $"POST {Account(submitted)}?command=approve", $"POST {Account(submitted)}?command=activate" }));
        Assert.That(WriteRequests.Where(write => write.Contains(approved.Account!.Number.ToString(), StringComparison.Ordinal) && write.Contains("command=a", StringComparison.Ordinal)),
            Is.EqualTo(new[] { $"POST {Account(approved)}?command=activate" }));
        HoldsEveryStepOnce(plan);
    }

    [Test]
    public async Task A_refused_withdrawal_stops_book_which_names_its_reference_and_the_error_code()
    {
        var (_, withdrawal) = FirstOf(StepKind.Withdrawal);
        var path = WriteOf(withdrawal)[5..];
        Bank.Interfere = sent => FakeBank.Below(sent) == path && sent.Body!.Contains(withdrawal.Reference, StringComparison.Ordinal)
            ? FakeBank.Interference.Refused(403, "validation.msg.domain.rule.violation", "error.msg.savingsaccount.transaction.insufficient.account.balance")
            : null;

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(withdrawal.Reference).And.Contain("error.msg.savingsaccount.transaction.insufficient.account.balance"));
        Assert.That(Bank.Requests[^1], Is.EqualTo(WriteOf(withdrawal)));
    }

    [Test]
    public async Task A_conflict_is_a_refusal_like_any_other_and_the_deposit_was_sent_once()
    {
        var (_, deposit) = FirstOf(StepKind.Deposit);
        Bank.Interfere = sent => sent.Body!.Contains(deposit.Reference, StringComparison.Ordinal)
            ? FakeBank.Interference.Refused(409, "error.msg.platform.service.query.conflict")
            : null;

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(deposit.Reference).And.Contain("error.msg.platform.service.query.conflict"));
        Assert.That(Bank.Writes.Count(write => write.Body!.Contains(deposit.Reference, StringComparison.Ordinal)), Is.EqualTo(1));
        Assert.That(Bank.Requests[^1], Is.EqualTo(WriteOf(deposit)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_deposit_with_no_response_stops_book_and_a_second_run_goes_on_with_what_is_missing(bool tookEffect)
    {
        var plan = PlanOf(First);
        var (index, deposit) = FirstOf(StepKind.Deposit);
        Bank.Interfere = sent => sent.Body!.Contains($"\"externalId\":\"{deposit.Reference}\"", StringComparison.Ordinal)
            ? FakeBank.Interference.NoResponse(tookEffect)
            : null;

        Assert.That(await Book(), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(deposit.Reference));
        var first = Bank.Requests.Count;

        Bank.Interfere = _ => null;
        Assert.That(await Book(), Is.EqualTo(Command.Done), Error.ToString());

        var second = Bank.Requests.Skip(first).Where(request => !request.StartsWith("GET ", StringComparison.Ordinal));
        var expected = WritesOf(plan.Steps.Skip(tookEffect ? index + 1 : index));
        Assert.That(second, Is.EqualTo(expected));
        HoldsEveryStepOnce(plan);
    }

    /// <summary>MG6 R22: the look at a customer's identifiers finds the one whose answer was lost.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task A_tax_number_with_no_response_stops_book_and_a_second_run_sends_it_only_when_it_took_no_effect(bool tookEffect)
    {
        var plan = PlanOf(First);
        var step = LastOf(plan, StepKind.TaxNumber);
        Bank.Interfere = sent => sent.Body!.Contains($"\"documentKey\":\"{step.TaxNumber}\"", StringComparison.Ordinal) ? FakeBank.Interference.NoResponse(tookEffect) : null;

        Assert.That(await Book(), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(step.Reference).And.Contain(step.Customer!.Number));
        var first = Bank.Requests.Count;

        Bank.Interfere = _ => null;
        Assert.That(await Book(), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(Bank.Requests.Skip(first).Where(request => !request.StartsWith("GET ", StringComparison.Ordinal)), Is.EqualTo(tookEffect ? [] : new[] { $"POST {Identifiers(step)}" }));
        HoldsEveryStepOnce(plan);
    }

    [Test]
    public async Task An_account_of_an_earlier_date_that_Fineract_does_not_hold_stops_book()
    {
        var date = First.AddDays(1);
        HoldsBefore(date);
        var plan = PlanOf(date);
        var last = PlanOf(First).Steps[^1].Account?.Number.ToString();
        var step = plan.Steps.First(step => step.Kind is StepKind.Deposit or StepKind.Withdrawal && step.Account!.OpenedOn < date && step.Account.Number.ToString() != last);
        Bank.Accounts.Remove(step.Account!.Number.ToString());

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(step.Account.Number.ToString()).And.Contain("earlier business date"));
        Assert.That(WriteRequests, Has.None.Contains(step.Account.Number.ToString()));
    }
}
