using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R21 to R31: booking a business date, one operation of the tooling. It reads Fineract's business date, the
/// products and the payment type (R22), looks at the last step of the business date before (R23), and then carries
/// out the plan of the business date in its order, one request at a time (R24), looking before it writes (R25). It
/// writes one line for each step it carried out (R31). It reads no clock but the client's time limit and draws no
/// random number.
/// </summary>
public static class Booking
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string Locale = "en";

    /// <summary>R22: the payment type Fineract's image brings, which every deposit and withdrawal names.</summary>
    public const string PaymentTypeName = "Money Transfer";

    /// <summary>R25: the most entries the search of an account's transactions is asked for.</summary>
    public const int SearchLimit = 200;

    /// <summary>Books the plan of Fineract's business date and gives back how many steps it carried out.</summary>
    public static async Task<int> Run(FineractClient client, BankInput input, TextWriter output)
    {
        var date = await ReadBusinessDate(client);
        var products = await ReadProducts(client);
        var paymentType = await ReadPaymentType(client);
        if (date < input.FirstBusinessDate)
        {
            throw Refused($"Fineract's business date, {Text(date)}, is before the first business date of the bank, {Text(input.FirstBusinessDate)}.");
        }

        var missing = ReferenceData.Products.Select(product => product.ShortName).Where(name => !products.ContainsKey(name)).ToArray();
        if (missing.Length > 0)
        {
            throw Refused($"Fineract holds no product {string.Join(" and no product ", missing)}. load comes first: it loads the reference data.");
        }

        if (paymentType is not { } paymentTypeId)
        {
            throw Refused($"Fineract holds no payment type named {PaymentTypeName}, which every deposit and withdrawal names. Its image brings one.");
        }

        var plans = Generator.Plans(input).TakeWhile(plan => plan.Date <= date).ToList();
        var booking = new Book(client, products, paymentTypeId, output);
        if (LastStepBefore(plans.Take(plans.Count - 1)) is { } before
            && await booking.Look(before.Step, before.Date) != StepState.AsPlanned)
        {
            throw Refused(
                $"The business date {Text(before.Date)} was not booked: Fineract does not hold its last step, {before.Step.Line}. " +
                "book books one business date after the other, and a bank that book built has none left out.");
        }

        await booking.Carry(plans[^1]);
        return booking.Changes;
    }

    /// <summary>R23: the last step of the latest plan, of those given, that has a step; null when none has one.</summary>
    public static (DateOnly Date, Step Step)? LastStepBefore(IEnumerable<Plan> plansBefore) =>
        plansBefore.LastOrDefault(plan => plan.Steps.Count > 0) is { } plan ? (plan.Date, plan.Steps[^1]) : null;

    /// <summary>R22: a refusal before anything is written.</summary>
    private static ToolingException Refused(string why) => new($"{why} Nothing was written.");

    /// <summary>R22: Fineract's business date. A Fineract that has none is refused: book never sets or moves it.</summary>
    private static async Task<DateOnly> ReadBusinessDate(FineractClient client)
    {
        var dates = await Get(client, "/businessdate");
        var entry = dates.ValueKind == JsonValueKind.Array
            ? dates.EnumerateArray().FirstOrDefault(entry => Json.Text(entry, "type") == "BUSINESS_DATE")
            : default;
        return Json.Date(entry, "date")
            ?? throw Refused("Fineract has no business date. book books the business date Fineract has, and never sets or moves one.");
    }

    private static async Task<Dictionary<string, long>> ReadProducts(FineractClient client)
    {
        var products = await Get(client, "/savingsproducts");
        if (products.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return products.EnumerateArray()
            .Where(product => Json.Text(product, "shortName") is not null && Json.Long(product, "id") is not null)
            .ToDictionary(product => Json.Text(product, "shortName")!, product => Json.Long(product, "id")!.Value);
    }

    private static async Task<long?> ReadPaymentType(FineractClient client)
    {
        var types = await Get(client, "/paymenttypes");
        return types.ValueKind == JsonValueKind.Array
            && types.EnumerateArray().FirstOrDefault(type => Json.Text(type, "name") == PaymentTypeName) is { ValueKind: JsonValueKind.Object } found
                ? Json.Long(found, "id")
                : null;
    }

    private static async Task<JsonElement> Get(FineractClient client, string path) =>
        await client.Send(HttpMethod.Get, path) switch
        {
            Answer answer => answer.Body,
            Refusal refusal => throw new ToolingException($"Reading GET {path}: {refusal}"),
            _ => throw new InvalidOperationException(),
        };

    private static string Text(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>The booking of one business date: what it learnt of Fineract's ids, and what it carried out.</summary>
    private sealed class Book(FineractClient client, Dictionary<string, long> products, long paymentType, TextWriter output)
    {
        private readonly Dictionary<string, long> _clientIds = [];
        private readonly HashSet<string> _opened = [];
        private readonly Dictionary<string, Dictionary<string, JsonElement>?> _searched = [];

        /// <summary>How many steps were carried out.</summary>
        public int Changes { get; private set; }

        /// <summary>Carries out every step of the plan that Fineract does not hold, in the plan's order.</summary>
        public async Task Carry(Plan plan)
        {
            foreach (var step in plan.Steps)
            {
                var state = await Look(step, plan.Date);
                switch (state)
                {
                    case StepState.AsPlanned:
                        continue;
                    case StepState.NotBookedBefore:
                        throw new ToolingException(
                            $"Fineract does not hold {Describe(step)}, which the plan opened on an earlier business date: an earlier " +
                            $"business date was not booked. book stopped before {step.Reference} and sent nothing for it.");
                }

                await CarryOut(step, plan.Date, state);
                output.WriteLine(step.Line);
                Changes++;
            }
        }

        /// <summary>
        /// R25: whether Fineract holds a step of the plan of <paramref name="date"/>. A look sees only what the plan
        /// names.
        /// </summary>
        public async Task<StepState> Look(Step step, DateOnly date)
        {
            switch (step.Kind)
            {
                case StepKind.OpenCustomer:
                    var customer = await Read($"/clients/external-id/{step.Customer!.Number}");
                    if (customer is not { } held)
                    {
                        return StepState.Missing;
                    }

                    _clientIds[step.Customer.Number] = Json.Long(held, "id")!.Value;
                    return StepState.AsPlanned;
                case StepKind.OpenAccount:
                    if (await ClientIdOf(step.Account!.Customer) is null)
                    {
                        return step.Account.Customer.OpenedOn < date ? StepState.NotBookedBefore : StepState.Missing;
                    }

                    var opened = await Read(AccountPath(step));
                    return Json.Long(Json.Property(opened, "status"), "id") switch
                    {
                        null when opened is null => StepState.Missing,
                        100 => StepState.Submitted,
                        200 => StepState.Approved,
                        _ => StepState.AsPlanned,
                    };
                case StepKind.Close:
                    if (await Read(AccountPath(step)) is not { } closing)
                    {
                        return StepState.NotBookedBefore;
                    }

                    return Json.Long(Json.Property(closing, "status"), "id") == 600 ? StepState.AsPlanned : StepState.Missing;
                default:
                    var number = step.Account!.Number.ToString();
                    if (_opened.Contains(number))
                    {
                        return StepState.Missing;
                    }

                    if (await Search(step, date) is not { } entries)
                    {
                        return step.Account.OpenedOn < date ? StepState.NotBookedBefore : StepState.Missing;
                    }

                    return entries.ContainsKey(step.Reference) ? StepState.AsPlanned : StepState.Missing;
            }
        }

        /// <summary>
        /// R25: one search of an account's transactions of a date, for all of its steps of that date: the entries by
        /// their external ids, or null when Fineract does not hold the account.
        /// </summary>
        private async Task<Dictionary<string, JsonElement>?> Search(Step step, DateOnly date)
        {
            var number = step.Account!.Number.ToString();
            if (_searched.TryGetValue(number, out var known))
            {
                return known;
            }

            var page = await Read($"{AccountPath(step)}/transactions/search?fromDate={Text(date)}&toDate={Text(date)}&dateFormat={DateFormat}&locale={Locale}&limit={SearchLimit}");
            Dictionary<string, JsonElement>? entries = null;
            if (page is { } found)
            {
                entries = [];
                if (Json.Property(found, "content") is { ValueKind: JsonValueKind.Array } content)
                {
                    foreach (var entry in content.EnumerateArray())
                    {
                        if (Json.Text(entry, "externalId") is { } reference)
                        {
                            entries.TryAdd(reference, entry);
                        }
                    }
                }
            }

            _searched[number] = entries;
            return entries;
        }

        /// <summary>Fineract's id of a customer, from this run or from a read; null when Fineract does not hold it.</summary>
        private async Task<long?> ClientIdOf(PlannedCustomer customer)
        {
            if (_clientIds.TryGetValue(customer.Number, out var known))
            {
                return known;
            }

            if (await Read($"/clients/external-id/{customer.Number}") is not { } held)
            {
                return null;
            }

            var id = Json.Long(held, "id")!.Value;
            _clientIds[customer.Number] = id;
            return id;
        }

        /// <summary>
        /// R26: the requests of a step, with the bodies of the spec. An account opened in part gets only the requests
        /// it still lacks.
        /// </summary>
        private async Task CarryOut(Step step, DateOnly date, StepState state)
        {
            var day = Text(date);
            switch (step.Kind)
            {
                case StepKind.OpenCustomer:
                    var customer = step.Customer!;
                    var body = new JsonObject { ["officeId"] = ReferenceData.OfficeId };
                    if (customer.Kind == CustomerKind.Person)
                    {
                        body["legalFormId"] = 1;
                        body["firstname"] = customer.GivenName;
                        body["lastname"] = customer.FamilyName;
                    }
                    else
                    {
                        body["legalFormId"] = 2;
                        body["fullname"] = customer.FullName;
                    }

                    body["externalId"] = customer.Number;
                    body["active"] = true;
                    body["activationDate"] = day;
                    body["submittedOnDate"] = day;
                    var created = await Write(step, "/clients", body);
                    _clientIds[customer.Number] = Json.Long(created, "clientId") ?? Json.Long(created, "resourceId")
                        ?? throw Stopped(step, "POST /clients: Fineract's answer names no clientId.", null);
                    break;
                case StepKind.OpenAccount:
                    var account = step.Account!;
                    if (state == StepState.Missing)
                    {
                        await Write(step, "/savingsaccounts", new JsonObject
                        {
                            ["clientId"] = _clientIds[account.Customer.Number],
                            ["productId"] = products[account.Product.ShortName],
                            ["externalId"] = account.Number.ToString(),
                            ["submittedOnDate"] = day,
                        });
                    }

                    if (state != StepState.Approved)
                    {
                        await Write(step, $"{AccountPath(step)}?command=approve", new JsonObject { ["approvedOnDate"] = day });
                    }

                    await Write(step, $"{AccountPath(step)}?command=activate", new JsonObject { ["activatedOnDate"] = day });
                    _opened.Add(account.Number.ToString());
                    break;
                case StepKind.Deposit or StepKind.Withdrawal:
                    var command = step.Kind == StepKind.Deposit ? "deposit" : "withdrawal";
                    await Write(step, $"{AccountPath(step)}/transactions?command={command}", new JsonObject
                    {
                        ["transactionDate"] = day,
                        ["transactionAmount"] = step.Amount!.ToDecimal(),
                        ["paymentTypeId"] = paymentType,
                        ["externalId"] = step.Reference,
                    });
                    break;
                case StepKind.Hold:
                    await Write(step, $"{AccountPath(step)}/transactions?command=holdAmount", new JsonObject
                    {
                        ["transactionDate"] = day,
                        ["transactionAmount"] = step.Amount!.ToDecimal(),
                        ["reasonForBlock"] = step.Reference,
                        ["externalId"] = step.Reference,
                    });
                    break;
                case StepKind.Release:
                    await Write(step, $"{AccountPath(step)}/transactions/external-id/{step.HoldReference}?command=releaseAmount", new JsonObject
                    {
                        ["externalId"] = step.Reference,
                        ["transactionDate"] = day,
                    });
                    break;
                default:
                    await Write(step, $"{AccountPath(step)}?command=close", new JsonObject { ["closedOnDate"] = day });
                    break;
            }
        }

        private static string AccountPath(Step step) => $"/savingsaccounts/external-id/{step.Account!.Number}";

        /// <summary>A read of a look: the answer, or null for the refusal <c>error.msg.resource.not.found</c>.</summary>
        private async Task<JsonElement?> Read(string path) =>
            await client.Send(HttpMethod.Get, path) switch
            {
                Answer answer => answer.Body,
                Refusal { Code: "error.msg.resource.not.found" } => null,
                Refusal refusal => throw new ToolingException($"Reading GET {path}: {refusal}"),
                _ => throw new InvalidOperationException(),
            };

        /// <summary>
        /// R28: sends one write, once, with the date format and locale beside its dates. A refusal or a failure stops
        /// book, which names the step and, for a refusal, Fineract's error codes. It does not try again.
        /// </summary>
        private async Task<JsonElement> Write(Step step, string path, JsonObject body)
        {
            body["dateFormat"] = DateFormat;
            body["locale"] = Locale;
            FineractResult result;
            try
            {
                result = await client.Send(HttpMethod.Post, path, body);
            }
            catch (FineractFailure failure)
            {
                throw Stopped(step, $"{failure.Message} Whether Fineract carried it out is not known: the next book looks.", failure);
            }

            return result switch
            {
                Answer answer => answer.Body,
                Refusal refusal => throw Stopped(step, $"POST {path}: {refusal}", null),
                _ => throw new InvalidOperationException(),
            };
        }

        private static ToolingException Stopped(Step step, string why, Exception? inner) => new(
            $"book stopped at {step.Reference}, {Describe(step)}. {why}{Environment.NewLine}" +
            "What it booked before stays. The next book finds it and goes on with the rest.",
            inner);

        /// <summary>A step in words: its kind and the customer number or account number it concerns.</summary>
        private static string Describe(Step step) => step.Kind switch
        {
            StepKind.OpenCustomer => $"the customer {step.Customer!.Number}",
            StepKind.OpenAccount => $"the account {step.Account!.Number}",
            StepKind.Close => $"the closing of the account {step.Account!.Number}",
            _ => $"the account {step.Account!.Number}",
        };
    }
}
