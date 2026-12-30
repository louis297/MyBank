using System.Globalization;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// What the tests of <c>book</c> share (LG3, "Test list"): a password store with the api password, and a stand-in
/// for Fineract that holds a bank. After each test it checks what holds in every test of <c>book</c>: no two requests
/// were under way at once (R24), and no request carried an <c>Idempotency-Key</c> (R30).
/// </summary>
public abstract class BookFixture : CommandFixture
{
    public static readonly DateOnly First = new(2026, 11, 1);

    public static readonly string[] Reads = ["GET /businessdate", "GET /savingsproducts", "GET /paymenttypes", "GET /codes/name/Customer%20Identifier/codevalues"];

    protected FakeBank Bank { get; private set; } = null!;

    [SetUp]
    public void MakeStoreAndBank()
    {
        Store.Get(PasswordName.Api);
        Bank = new FakeBank(Network);
    }

    [TearDown]
    public void OneRequestAtATimeAndNoIdempotencyKey()
    {
        Assert.That(Bank.MostInFlight, Is.LessThanOrEqualTo(1));
        Assert.That(Network.Sent.Where(sent => sent.Header("Idempotency-Key") is not null), Is.Empty);
    }

    protected Task<int> Book(params string[] words) => Run(["book", .. words]);

    /// <summary>The default bank's plans, one after the other, from the first business date to <paramref name="date"/>.</summary>
    public static IReadOnlyList<Plan> PlansTo(DateOnly date) => PlansTo(BankInput.Default, date);

    /// <summary>A bank's plans, one after the other, from the first business date to <paramref name="date"/>.</summary>
    public static IReadOnlyList<Plan> PlansTo(BankInput input, DateOnly date) =>
        [.. Banks.PlansOf(input).TakeWhile(plan => plan.Date <= date)];

    /// <summary>The default bank's plan of a date.</summary>
    public static Plan PlanOf(DateOnly date) => Banks.PlansOf(BankInput.Default).Single(plan => plan.Date == date);

    /// <summary>The last step of a kind in a plan, which must have one.</summary>
    public static Step LastOf(Plan plan, StepKind kind)
    {
        var step = plan.Steps.LastOrDefault(step => step.Kind == kind);
        Assert.That(step, Is.Not.Null, $"the plan of {Text(plan.Date)} has no step {kind}");
        return step!;
    }

    /// <summary>Holds every plan before <paramref name="date"/> and sets the business date to it.</summary>
    protected void HoldsBefore(DateOnly date)
    {
        Bank.Holds(PlansTo(date.AddDays(-1)));
        Bank.BusinessDate = date;
    }

    public static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Account(Step step) => $"/savingsaccounts/external-id/{step.Account!.Number}";

    public static string Search(string account, DateOnly date) =>
        $"{account}/transactions/search?fromDate={Text(date)}&toDate={Text(date)}&dateFormat=yyyy-MM-dd&locale=en&limit=200";

    /// <summary>MG6 R22: the path of the identifiers of a step's customer, with the id that the stand-in gave it.</summary>
    protected string Identifiers(Step step) => $"/clients/{Bank.Customers[step.Customer!.Number].Id}/identifiers";

    /// <summary>MG6 R22: the path of the product whose rate a step changes, with the id that the stand-in gave it.</summary>
    protected string Product(Step step) => $"/savingsproducts/{Bank.Products[step.NewRate!.Value.Product.ShortName]}";

    /// <summary>The write that carries out a transaction step, a closing, or one of the requests that open an account.</summary>
    public static string WriteOf(Step step) => step.Kind switch
    {
        StepKind.Deposit => $"POST {Account(step)}/transactions?command=deposit",
        StepKind.Withdrawal => $"POST {Account(step)}/transactions?command=withdrawal",
        StepKind.Hold => $"POST {Account(step)}/transactions?command=holdAmount",
        StepKind.Release => $"POST {Account(step)}/transactions/external-id/{step.HoldReference}?command=releaseAmount",
        StepKind.Close or StepKind.ClosePaid => $"POST {Account(step)}?command=close",
        StepKind.Block => $"POST {Account(step)}?command={step.Block!.Command}",
        StepKind.PostInterest => $"POST {Account(step)}?command=postInterest",
        StepKind.Undo => $"POST {Account(step)}/transactions/external-id/{step.Undoes!.Reference}?command=undo",
        _ => throw new ArgumentOutOfRangeException(nameof(step)),
    };

    /// <summary>The writes that carry out steps of which Fineract holds nothing, in order.</summary>
    protected IEnumerable<string> WritesOf(IEnumerable<Step> steps)
    {
        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case StepKind.OpenCustomer:
                    yield return "POST /clients";
                    break;
                case StepKind.OpenAccount:
                    yield return "POST /savingsaccounts";
                    yield return $"POST {Account(step)}?command=approve";
                    yield return $"POST {Account(step)}?command=activate";
                    break;
                case StepKind.ApplyAccount:
                    yield return "POST /savingsaccounts";
                    break;
                case StepKind.ChangeRate:
                    yield return $"PUT {Product(step)}";
                    break;
                case StepKind.TaxNumber:
                    yield return $"POST {Identifiers(step)}";
                    break;
                default:
                    yield return WriteOf(step);
                    break;
            }
        }
    }

    /// <summary>The bodies of the writes that carry out a step of the plan of a date, as the specs give them, with the ids the stand-in gave.</summary>
    protected IEnumerable<JsonNode> BodiesOf(Step step, DateOnly planned)
    {
        const string Tail = "\"dateFormat\":\"yyyy-MM-dd\",\"locale\":\"en\"";
        var date = Text(step.Dated ?? planned);
        switch (step.Kind)
        {
            case StepKind.OpenCustomer:
                var customer = step.Customer!;
                var names = customer.Kind == CustomerKind.Person
                    ? $"\"legalFormId\":1,\"firstname\":\"{customer.GivenName}\",\"lastname\":\"{customer.FamilyName}\""
                    : $"\"legalFormId\":2,\"fullname\":\"{customer.FullName}\"";
                yield return JsonNode.Parse($"{{\"officeId\":1,{names},\"externalId\":\"{customer.Number}\",\"active\":true,\"activationDate\":\"{date}\",\"submittedOnDate\":\"{date}\",{Tail}}}")!;
                break;
            case StepKind.OpenAccount or StepKind.ApplyAccount:
                var account = step.Account!;
                var clientId = Bank.Customers[account.Customer.Number].Id;
                var productId = Bank.Products[account.Product.ShortName];
                yield return JsonNode.Parse($"{{\"clientId\":{clientId},\"productId\":{productId},\"externalId\":\"{account.Number}\",\"submittedOnDate\":\"{date}\",{Tail}}}")!;
                if (step.Kind == StepKind.ApplyAccount)
                {
                    break;
                }

                yield return JsonNode.Parse($"{{\"approvedOnDate\":\"{date}\",{Tail}}}")!;
                yield return JsonNode.Parse($"{{\"activatedOnDate\":\"{date}\",{Tail}}}")!;
                break;
            case StepKind.Deposit or StepKind.Withdrawal:
                yield return JsonNode.Parse($"{{\"transactionDate\":\"{date}\",\"transactionAmount\":{step.Amount!.Text},\"paymentTypeId\":17,\"externalId\":\"{step.Reference}\",{Tail}}}")!;
                break;
            case StepKind.Hold:
                yield return JsonNode.Parse($"{{\"transactionDate\":\"{date}\",\"transactionAmount\":{step.Amount!.Text},\"reasonForBlock\":\"{step.Reference}\",\"externalId\":\"{step.Reference}\",{Tail}}}")!;
                break;
            case StepKind.Release:
                yield return JsonNode.Parse($"{{\"externalId\":\"{step.Reference}\",\"transactionDate\":\"{date}\",{Tail}}}")!;
                break;
            case StepKind.Close:
                yield return JsonNode.Parse($"{{\"closedOnDate\":\"{date}\",{Tail}}}")!;
                break;
            case StepKind.ClosePaid:
                yield return JsonNode.Parse($"{{\"closedOnDate\":\"{date}\",\"withdrawBalance\":true,\"paymentTypeId\":17,{Tail}}}")!;
                break;
            case StepKind.Block:
                yield return JsonNode.Parse($"{{\"reasonForBlock\":\"{step.Reference}\"}}")!;
                break;
            case StepKind.PostInterest:
                yield return null!;
                break;
            case StepKind.Undo:
                yield return new JsonObject();
                break;
            case StepKind.ChangeRate:
                yield return JsonNode.Parse($"{{\"nominalAnnualInterestRate\":{step.NewRate!.Value.Rate.ToString(CultureInfo.InvariantCulture)},\"locale\":\"en\"}}")!;
                break;
            case StepKind.TaxNumber:
                yield return JsonNode.Parse($"{{\"documentTypeId\":{Bank.IdentifierTypes["IRD number"]},\"documentKey\":\"{step.TaxNumber}\",\"status\":\"Active\"}}")!;
                break;
            default:
                throw new AssertionException($"The test knows no body of a step {step.Kind}.");
        }
    }

    /// <summary>The look of R25 at one step, as the requests it sends, when it knows no id of the step's customer.</summary>
    protected IEnumerable<string> LookOf(Step step, DateOnly date) => step.Kind switch
    {
        StepKind.OpenCustomer => [$"GET /clients/external-id/{step.Customer!.Number}"],
        StepKind.OpenAccount or StepKind.ApplyAccount => [$"GET /clients/external-id/{step.Account!.Customer.Number}", $"GET {Account(step)}"],
        StepKind.Close or StepKind.ClosePaid or StepKind.Block => [$"GET {Account(step)}"],
        StepKind.TaxNumber => [$"GET /clients/external-id/{step.Customer!.Number}", $"GET {Identifiers(step)}"],
        StepKind.ChangeRate => [$"GET {Product(step)}"],
        StepKind.Undo => [$"GET {Account(step)}/transactions/external-id/{step.Undoes!.Reference}"],
        _ => [$"GET {Search(Account(step), date)}"],
    };

    /// <summary>
    /// The requests <c>book</c> sends after the reads of R22 and the look of R23, for a plan of which Fineract holds
    /// nothing while it holds every plan before it: the plan's own looks and writes, in its order.
    /// </summary>
    protected IEnumerable<string> RequestsOf(Plan plan)
    {
        var opened = new HashSet<string>();
        var customers = new HashSet<string>();
        var searched = new HashSet<string>();
        foreach (var step in plan.Steps)
        {
            switch (step.Kind)
            {
                case StepKind.OpenCustomer:
                    customers.Add(step.Customer!.Number);
                    yield return $"GET /clients/external-id/{step.Customer.Number}";
                    yield return "POST /clients";
                    break;
                case StepKind.OpenAccount:
                    if (!customers.Contains(step.Account!.Customer.Number))
                    {
                        yield return $"GET /clients/external-id/{step.Account.Customer.Number}";
                    }

                    opened.Add(step.Account.Number.ToString());
                    yield return $"GET {Account(step)}";
                    yield return "POST /savingsaccounts";
                    yield return $"POST {Account(step)}?command=approve";
                    yield return $"POST {Account(step)}?command=activate";
                    break;
                case StepKind.Close:
                    yield return $"GET {Account(step)}";
                    yield return WriteOf(step);
                    break;
                case StepKind.TaxNumber:
                    yield return $"GET {Identifiers(step)}";
                    yield return $"POST {Identifiers(step)}";
                    break;
                default:
                    var number = step.Account!.Number.ToString();
                    if (!opened.Contains(number) && searched.Add(number))
                    {
                        yield return $"GET {Search(Account(step), plan.Date)}";
                    }

                    yield return WriteOf(step);
                    break;
            }
        }
    }

    /// <summary>The body of a request, as JSON.</summary>
    public static JsonNode? Body(SentRequest sent) => sent.Body is null ? null : JsonNode.Parse(sent.Body);

    /// <summary>The writes of a run that are not reads, as method and path.</summary>
    protected IEnumerable<string> WriteRequests => Bank.Requests.Where(request => !request.StartsWith("GET ", StringComparison.Ordinal));
}
