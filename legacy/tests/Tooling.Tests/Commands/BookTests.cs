using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG3 R21, R22, R24 to R26, R31: booking a business date, and the verb <c>book</c>.</summary>
public sealed class BookTests : BookFixture
{
    private static readonly string[] SpecBodies = ["transactionAmount\":250000.00,"];

    [Test]
    public async Task On_the_first_business_date_the_handler_sees_the_reads_then_each_step_in_the_order_of_the_plan()
    {
        var plan = PlanOf(First);

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo(Reads.Concat(RequestsOf(plan))));
        Assert.That(Bank.Requests, Has.None.Contains("/transactions/search"));
        Assert.That(OutputLines, Is.EqualTo(plan.Steps.Select(step => step.Line)));
        Assert.That(Bank.Customers, Has.Count.EqualTo(103));
    }

    [Test]
    public async Task Each_body_is_the_one_of_the_spec_with_the_plans_values_and_the_ids_the_answers_gave()
    {
        var plan = PlanOf(First);

        await Book();

        var writes = Bank.Writes;
        var index = 0;
        foreach (var step in plan.Steps)
        {
            foreach (var expected in BodiesOf(step))
            {
                var sent = writes[index++];
                Assert.That(Body(sent), Is.EqualTo(expected).Using<JsonNode>(JsonNode.DeepEquals), $"{step.Line}: {sent.Body}");
                Assert.That(sent.ContentType, Is.EqualTo("application/json"));
                if (expected["transactionAmount"] is not null)
                {
                    Assert.That(sent.Body, Does.Contain($"\"transactionAmount\":{step.Amount!.Text},"), "the amount with the places of its currency");
                }
            }
        }

        Assert.That(index, Is.EqualTo(writes.Count));
        Assert.That(writes.Select(write => write.Body), Has.Some.Contains(SpecBodies[0]));
        Assert.That(Bank.IdentifierTypes["IRD number"], Is.Not.EqualTo(23), "the stand-in gives the type an id of its own");
    }

    [Test]
    public async Task The_ids_sent_are_those_the_stand_in_answered_with_none_of_them_1_to_4()
    {
        await Book();

        var accounts = Bank.Writes.Where(write => FakeBank.Below(write) == "/savingsaccounts").Select(write => Body(write)!).ToArray();
        Assert.That(accounts, Is.Not.Empty);
        foreach (var account in accounts)
        {
            var number = (string)account["externalId"]!;
            var customer = Bank.Customers.Values.Single(held => held.Id == Bank.Accounts[number].ClientId);
            Assert.That((long)account["clientId"]!, Is.EqualTo(customer.Id).And.GreaterThan(4));
            Assert.That((long)account["productId"]!, Is.EqualTo(Bank.Accounts[number].ProductId).And.GreaterThan(4));
        }

        var deposits = Bank.Writes.Where(write => FakeBank.Below(write).EndsWith("command=deposit", StringComparison.Ordinal)).ToArray();
        Assert.That(deposits.Select(write => (long)Body(write)!["paymentTypeId"]!), Has.All.EqualTo(17));
    }

    [Test]
    public async Task On_a_later_business_date_the_look_of_the_date_before_comes_first_and_then_one_search_for_each_account()
    {
        var date = First.AddDays(1);
        HoldsBefore(date);
        var before = PlanOf(First);

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Bank.Requests, Is.EqualTo(Reads.Concat(LookOf(before.Steps[^1], First)).Concat(RequestsOf(PlanOf(date)))));
        Assert.That(OutputLines, Is.EqualTo(PlanOf(date).Steps.Select(step => step.Line)));
    }

    [Test]
    public async Task An_account_opened_after_its_customer_is_opened_with_the_id_the_read_of_its_customer_gave()
    {
        var (date, step) = Banks.StepsOf(BankInput.Default)
            .First(item => item.Step.Kind == StepKind.OpenAccount && item.Step.Account!.Customer.OpenedOn < item.Date);
        HoldsBefore(date);

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        var requests = Bank.Requests.ToList();
        var start = requests.IndexOf($"GET /clients/external-id/{step.Account!.Customer.Number}");
        Assert.That(start, Is.GreaterThan(0));
        Assert.That(requests.Skip(start).Take(5), Is.EqualTo(new[]
        {
            $"GET /clients/external-id/{step.Account.Customer.Number}",
            $"GET {Account(step)}",
            "POST /savingsaccounts",
            $"POST {Account(step)}?command=approve",
            $"POST {Account(step)}?command=activate",
        }));
        var opened = Bank.Writes.Single(write => FakeBank.Below(write) == "/savingsaccounts" && (string?)Body(write)!["externalId"] == step.Account.Number.ToString());
        Assert.That((long)Body(opened)!["clientId"]!, Is.EqualTo(Bank.Customers[step.Account.Customer.Number].Id));
    }

    [Test]
    public async Task A_release_is_sent_to_the_route_of_its_hold_and_a_closing_after_the_read_of_its_account()
    {
        var (date, release) = Banks.StepsOf(BankInput.Default).First(item => item.Step.Kind == StepKind.Release && item.Date > First);
        HoldsBefore(date);

        Assert.That(await Book(), Is.EqualTo(Command.Done), Error.ToString());
        var sent = Bank.Writes.Single(write => FakeBank.Below(write) == WriteOf(release)[5..]);
        Assert.That(Body(sent), Is.EqualTo(JsonNode.Parse($"{{\"externalId\":\"{release.Reference}\",\"transactionDate\":\"{Text(date)}\",\"dateFormat\":\"yyyy-MM-dd\",\"locale\":\"en\"}}")).Using<JsonNode>(JsonNode.DeepEquals));
        Assert.That(Bank.Accounts[release.Account!.Number.ToString()].Transactions.Single(held => held.ExternalId == release.HoldReference).ReleaseTransactionId, Is.Not.Zero);
    }

    [Test]
    public async Task A_closing_reads_its_account_and_then_closes_it()
    {
        var (date, close) = Banks.StepsOf(BankInput.Default).First(item => item.Step.Kind == StepKind.Close);
        HoldsBefore(date);

        Assert.That(await Book(), Is.EqualTo(Command.Done), Error.ToString());
        var requests = Bank.Requests.ToList();
        var write = requests.IndexOf(WriteOf(close));
        Assert.That(requests[write - 1], Is.EqualTo($"GET {Account(close)}"));
        Assert.That(Bank.Accounts[close.Account!.Number.ToString()].Status, Is.EqualTo(600));
    }

    [Test]
    public async Task Book_with_an_argument_exits_with_2()
    {
        Assert.That(await Run("book", "extra"), Is.EqualTo(Command.Wrong));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_Fineract_cannot_be_reached_book_exits_with_1_and_names_start()
    {
        Network.Respond = (_, _) => Task.FromResult(FakeFineract.NoResponse());

        Assert.That(await Book(), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("start"));
    }

    [Test]
    public async Task With_no_api_password_book_exits_with_1_names_start_and_changes_no_store()
    {
        File.Delete(StorePath);

        Assert.That(await Book(), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("start"));
        Assert.That(File.Exists(StorePath), Is.False);
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_Fineract_refuses_the_credential_book_exits_with_1()
    {
        Network.Respond = (_, _) => Task.FromResult(CannedHandler.CannedResponse(401, "authentication-refused"));

        Assert.That(await Book(), Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("401"));
    }

    /// <summary>The bodies of the writes that carry out a step on the first business date, as the spec gives them.</summary>
    private IEnumerable<JsonNode> BodiesOf(Step step)
    {
        const string Tail = "\"dateFormat\":\"yyyy-MM-dd\",\"locale\":\"en\"";
        const string Date = "2026-11-01";
        switch (step.Kind)
        {
            case StepKind.OpenCustomer:
                var customer = step.Customer!;
                var names = customer.Kind == CustomerKind.Person
                    ? $"\"legalFormId\":1,\"firstname\":\"{customer.GivenName}\",\"lastname\":\"{customer.FamilyName}\""
                    : $"\"legalFormId\":2,\"fullname\":\"{customer.FullName}\"";
                yield return JsonNode.Parse($"{{\"officeId\":1,{names},\"externalId\":\"{customer.Number}\",\"active\":true,\"activationDate\":\"{Date}\",\"submittedOnDate\":\"{Date}\",{Tail}}}")!;
                break;
            case StepKind.OpenAccount:
                var account = step.Account!;
                var clientId = Bank.Customers[account.Customer.Number].Id;
                var productId = Bank.Products[account.Product.ShortName];
                yield return JsonNode.Parse($"{{\"clientId\":{clientId},\"productId\":{productId},\"externalId\":\"{account.Number}\",\"submittedOnDate\":\"{Date}\",{Tail}}}")!;
                yield return JsonNode.Parse($"{{\"approvedOnDate\":\"{Date}\",{Tail}}}")!;
                yield return JsonNode.Parse($"{{\"activatedOnDate\":\"{Date}\",{Tail}}}")!;
                break;
            case StepKind.Deposit or StepKind.Withdrawal:
                yield return JsonNode.Parse($"{{\"transactionDate\":\"{Date}\",\"transactionAmount\":{step.Amount!.Text},\"paymentTypeId\":17,\"externalId\":\"{step.Reference}\",{Tail}}}")!;
                break;
            case StepKind.Hold:
                yield return JsonNode.Parse($"{{\"transactionDate\":\"{Date}\",\"transactionAmount\":{step.Amount!.Text},\"reasonForBlock\":\"{step.Reference}\",\"externalId\":\"{step.Reference}\",{Tail}}}")!;
                break;
            case StepKind.TaxNumber:
                yield return JsonNode.Parse($"{{\"documentTypeId\":{Bank.IdentifierTypes["IRD number"]},\"documentKey\":\"{step.TaxNumber}\",\"status\":\"Active\"}}")!;
                break;
            default:
                throw new AssertionException($"The first business date has no step {step.Kind}.");
        }
    }
}
