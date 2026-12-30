using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R21 to R31: booking a business date, one operation of the tooling. It reads Fineract's business date, the
/// products, the payment type and the type of a tax number (R22, MG6 R22), looks at the last step of the business date before (R23), and then carries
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
        var taxNumberType = await ReadTaxNumberType(client);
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

        if (taxNumberType is not { } taxNumberTypeId)
        {
            throw Refused($"Fineract's code {ReferenceData.IdentifierCode} has no value {ReferenceData.TaxNumberType}, the type of a tax number. load comes first: it loads the reference data.");
        }

        var plans = Generator.Plans(input).TakeWhile(plan => plan.Date <= date).ToList();
        var booking = new Book(client, new Ids(products, paymentTypeId, taxNumberTypeId), output);
        if (await LastStepNotBooked(booking, plans.Take(plans.Count - 1)) is { } before)
        {
            throw Refused(
                $"The business date {Text(before.Date)} was not booked: Fineract does not hold its last step, {before.Step.Line}. " +
                "book books one business date after the other, and a bank that book built has none left out.");
        }

        await booking.Carry(plans[^1]);
        return booking.Changes;
    }

    /// <summary>
    /// R33: the looks of R25 at every step of the plan of Fineract's business date, made by the code of book, which
    /// write nothing. For the live checks.
    /// </summary>
    internal static async Task<IReadOnlyList<(Step Step, StepLook Look)>> LookAt(FineractClient client, BankInput input)
    {
        var plan = Generator.PlanOf(input, await ReadBusinessDate(client));
        return await LookAt(client, plan.Steps.Select(step => (plan.Date, step)));
    }

    /// <summary>MG6 R41: the looks at these steps, each with the date of its plan.</summary>
    internal static async Task<IReadOnlyList<(Step Step, StepLook Look)>> LookAt(FineractClient client, IEnumerable<(DateOnly Date, Step Step)> steps)
    {
        var booking = new Book(client, new Ids(await ReadProducts(client), 0, 0), TextWriter.Null);
        var looks = new List<(Step, StepLook)>();
        foreach (var (date, step) in steps)
        {
            looks.Add((step, await booking.Look(step, date)));
        }

        return looks;
    }

    /// <summary>
    /// MG6 R27: the last step of the latest of these plans that has one, with its date, when Fineract does not hold it as
    /// planned; null when it does, or when none has a step. A read alone.
    /// </summary>
    internal static async Task<(DateOnly Date, Step Step)?> LastStepNotBooked(FineractClient client, IEnumerable<Plan> plans) =>
        await LastStepNotBooked(new Book(client, new Ids(await ReadProducts(client), 0, 0), TextWriter.Null), plans);

    /// <summary>R23: the same, by the looks of a booking.</summary>
    private static async Task<(DateOnly Date, Step Step)?> LastStepNotBooked(Book booking, IEnumerable<Plan> plans) =>
        LastStepBefore(plans) is { } last && (await booking.Look(last.Step, last.Date)).State != StepState.AsPlanned ? last : null;

    /// <summary>R23: the last step of the latest plan, of those given, that has a step; null when none has one.</summary>
    public static (DateOnly Date, Step Step)? LastStepBefore(IEnumerable<Plan> plansBefore) =>
        plansBefore.LastOrDefault(plan => plan.Steps.Count > 0) is { } plan ? (plan.Date, plan.Steps[^1]) : null;

    /// <summary>R22: a refusal before anything is written.</summary>
    private static ToolingException Refused(string why) => new($"{why} Nothing was written.");

    /// <summary>R22: Fineract's business date. A Fineract that has none is refused: book never sets or moves it.</summary>
    internal static async Task<DateOnly> ReadBusinessDate(FineractClient client)
    {
        var dates = await Get(client, "/businessdate");
        var entry = dates.ValueKind == JsonValueKind.Array
            ? dates.EnumerateArray().FirstOrDefault(entry => Json.Text(entry, "type") == "BUSINESS_DATE")
            : default;
        return Json.Date(entry, "date")
            ?? throw Refused("Fineract has no business date. book books the business date Fineract has, and never sets or moves one.");
    }

    internal static async Task<Dictionary<string, long>> ReadProducts(FineractClient client)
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

    internal static async Task<long?> ReadPaymentType(FineractClient client) => IdOf(await Get(client, "/paymenttypes"), PaymentTypeName);

    /// <summary>MG6 R22: Fineract's id of the type of client identifier under which it holds a tax number.</summary>
    internal static async Task<long?> ReadTaxNumberType(FineractClient client) =>
        IdOf(await Get(client, ReferenceData.IdentifierCodePath + "/codevalues"), ReferenceData.TaxNumberType);

    /// <summary>The id of the entry of a list that has a name, or null when none has it.</summary>
    private static long? IdOf(JsonElement list, string name) =>
        list.ValueKind == JsonValueKind.Array
        && list.EnumerateArray().FirstOrDefault(entry => Json.Text(entry, "name") == name) is { ValueKind: JsonValueKind.Object } found
            ? Json.Long(found, "id")
            : null;

    private static async Task<JsonElement> Get(FineractClient client, string path) =>
        await client.Send(HttpMethod.Get, path) switch
        {
            Answer answer => answer.Body,
            Refusal refusal => throw new ToolingException($"Reading GET {path}: {refusal}"),
            _ => throw new InvalidOperationException(),
        };

    private static string Text(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>R22: the ids that Fineract gave what the steps name: the products by short name, the payment type, the type of a tax number.</summary>
    private sealed record Ids(Dictionary<string, long> Products, long PaymentType, long TaxNumberType);

    /// <summary>The booking of one business date: what it learnt of Fineract's ids, and what it carried out.</summary>
    private sealed class Book(FineractClient client, Ids ids, TextWriter output)
    {
        private readonly Dictionary<string, long> _clientIds = [];
        private readonly HashSet<string> _opened = [];
        private readonly Dictionary<(string Number, DateOnly Date), Searched?> _searched = [];

        /// <summary>How many steps were carried out.</summary>
        public int Changes { get; private set; }

        /// <summary>Carries out every step of the plan that Fineract does not hold, in the plan's order.</summary>
        public async Task Carry(Plan plan)
        {
            foreach (var step in plan.Steps)
            {
                var look = await Look(step, plan.Date);
                switch (look.State)
                {
                    case StepState.AsPlanned:
                        continue;
                    case StepState.NotBookedBefore:
                        throw new ToolingException(
                            $"Fineract does not hold {Describe(step)}, which the plan opened on an earlier business date: an earlier " +
                            $"business date was not booked. book stopped before {step.Reference} and sent nothing for it.");
                    case StepState.Different:
                        var difference = look.Difference!;
                        throw new ToolingException(
                            $"Fineract holds something other than the plan at {step.Reference}, {Describe(step)} ({step.Line}). " +
                            $"{difference.Field}: the plan gives {difference.Ruled}, Fineract holds {difference.Held}.{Environment.NewLine}" +
                            "book sent nothing more, and never changes, undoes or reverses what Fineract holds. What it booked before " +
                            "stays. The bank is rebuilt, not kept: remove, start, load and the business dates again.");
                }

                await CarryOut(step, plan.Date, look.State);
                output.WriteLine(step.Line);
                Changes++;
            }
        }

        /// <summary>
        /// R25: whether Fineract holds a step of the plan of <paramref name="date"/>, by the look of its kind. A look
        /// sees only what the plan names, and compares the fields of the spec. A dated step is looked for by its own date
        /// (MG6 R23).
        /// </summary>
        public async Task<StepLook> Look(Step step, DateOnly planned)
        {
            var date = step.DateIn(planned);
            switch (step.Kind)
            {
                case StepKind.OpenCustomer:
                    var opening = step.Customer!;
                    if (await Read($"/clients/external-id/{opening.Number}") is not { } customer)
                    {
                        return StepLook.Missing;
                    }

                    var person = opening.Kind == CustomerKind.Person;
                    var fields = new Fields(customer);
                    fields.Long("legalForm.id", person ? 1 : 2);
                    if (person)
                    {
                        fields.Text("firstname", opening.GivenName!);
                        fields.Text("lastname", opening.FamilyName!);
                    }
                    else
                    {
                        fields.Text("fullname", opening.FullName!);
                    }

                    fields.Bool("active", true);
                    fields.Date("activationDate", date);
                    fields.Long("officeId", ReferenceData.OfficeId);
                    if (fields.Found is null && Json.Long(customer, "id") is { } id)
                    {
                        _clientIds[opening.Number] = id;
                    }

                    return fields.Look;
                case StepKind.OpenAccount or StepKind.ApplyAccount:
                    if (await ClientIdOf(step.Account!.Customer) is not { } clientId)
                    {
                        return step.Account.Customer.OpenedOn < planned ? StepLook.NotBookedBefore : StepLook.Missing;
                    }

                    if (await Read(AccountPath(step)) is not { } account)
                    {
                        return StepLook.Missing;
                    }

                    var opened = new Fields(account);
                    opened.Long("clientId", clientId);
                    opened.Long("savingsProductId", ids.Products[step.Account.Product.ShortName]);
                    if (step.Kind == StepKind.ApplyAccount)
                    {
                        opened.Long("status.id", 100);
                    }

                    if (opened.Found is not null || step.Kind == StepKind.ApplyAccount)
                    {
                        return opened.Look;
                    }

                    return Json.Long(Json.Property(account, "status"), "id") switch
                    {
                        300 => StepLook.AsPlanned,
                        100 => new StepLook(StepState.Submitted),
                        200 => new StepLook(StepState.Approved),
                        _ => Fields.Different("status.id", "300", Json.Held(Json.Property(account, "status"), "id")),
                    };
                case StepKind.ChangeRate:
                    var (ruled, rate) = step.NewRate!.Value;
                    if (await Read(ProductPath(ruled)) is not { } product)
                    {
                        return StepLook.NotBookedBefore;
                    }

                    if (Json.Decimal(product, "nominalAnnualInterestRate") == ruled.NominalAnnualInterestRate)
                    {
                        return StepLook.Missing;
                    }

                    var changed = new Fields(product);
                    changed.Decimal("nominalAnnualInterestRate", rate, rate.ToString(CultureInfo.InvariantCulture));
                    return changed.Look;
                case StepKind.Undo:
                    if (await Read(TransactionPath(step, step.Undoes!.Reference)) is not { } undoing)
                    {
                        return StepLook.NotBookedBefore;
                    }

                    var undone = new Fields(undoing);
                    undone.Text("transactionType.code", CodeOf(step.Undoes.Kind));
                    undone.Decimal("amount", step.Amount!.ToDecimal(), step.Amount.Text);
                    if (undone.Found is null && Json.Bool(undoing, "reversed") == false)
                    {
                        return StepLook.Missing;
                    }

                    undone.Bool("reversed", true);
                    return undone.Look;
                case StepKind.Block:
                    if (await Read(AccountPath(step)) is not { } blocking)
                    {
                        return StepLook.NotBookedBefore;
                    }

                    if (Json.Bool(Json.Property(blocking, "subStatus"), "none") == true)
                    {
                        return StepLook.Missing;
                    }

                    var blocked = new Fields(blocking);
                    blocked.Bool($"subStatus.{step.Block!.Command}", true);
                    return blocked.Look;
                case StepKind.Close or StepKind.ClosePaid:
                    if (await Read(AccountPath(step)) is not { } closing)
                    {
                        return StepLook.NotBookedBefore;
                    }

                    var status = Json.Long(Json.Property(closing, "status"), "id");
                    if (status == 300)
                    {
                        return StepLook.Missing;
                    }

                    var closed = new Fields(closing);
                    closed.Long("status.id", 600);
                    closed.Date("timeline.closedOnDate", date);
                    return closed.Look;
                case StepKind.TaxNumber:
                    if (await ClientIdOf(step.Customer!) is not { } holder)
                    {
                        return step.Customer!.OpenedOn < planned ? StepLook.NotBookedBefore : StepLook.Missing;
                    }

                    var identifiers = await Read(IdentifiersPath(holder));
                    var held = identifiers is { ValueKind: JsonValueKind.Array } list
                        ? list.EnumerateArray().FirstOrDefault(entry => Json.Text(Json.Property(entry, "documentType"), "name") == ReferenceData.TaxNumberType)
                        : default;
                    if (held.ValueKind != JsonValueKind.Object)
                    {
                        return StepLook.Missing;
                    }

                    var identifier = new Fields(held);
                    identifier.Text("documentKey", step.TaxNumber!);
                    return identifier.Look;
                default:
                    var number = step.Account!.Number.ToString();
                    if (_opened.Contains(number))
                    {
                        return StepLook.Missing;
                    }

                    if (await Search(step, date) is not { } searched)
                    {
                        return step.Account.OpenedOn < planned ? StepLook.NotBookedBefore : StepLook.Missing;
                    }

                    if (searched.Total > searched.Entries.Count + searched.WithoutReference)
                    {
                        return Fields.Different(
                            "total",
                            $"no more than the {(searched.Entries.Count + searched.WithoutReference).ToString(CultureInfo.InvariantCulture)} entries the answer gives",
                            searched.Total.ToString(CultureInfo.InvariantCulture));
                    }

                    // MG6 R22: a posting of interest carries no reference, and the plan knows no amount of it.
                    if (step.Kind == StepKind.PostInterest)
                    {
                        return searched.PostedInterest ? StepLook.AsPlanned : StepLook.Missing;
                    }

                    if (!searched.Entries.TryGetValue(step.Reference, out var entry))
                    {
                        return StepLook.Missing;
                    }

                    var transaction = new Fields(entry);
                    transaction.Text("transactionType.code", CodeOf(step.Kind));
                    transaction.Decimal("amount", step.Amount!.ToDecimal(), step.Amount.Text);
                    transaction.Bool("reversed", false);
                    return transaction.Look;
            }
        }

        /// <summary>R25: Fineract's code of the transaction a step makes.</summary>
        private static string CodeOf(StepKind kind) => "savingsAccountTransactionType." + kind switch
        {
            StepKind.PostInterest => "interestPosting",
            StepKind.Deposit => "deposit",
            StepKind.Withdrawal => "withdrawal",
            StepKind.Hold => "onHold",
            _ => "release",
        };

        /// <summary>What the search of an account's transactions of a date gave.</summary>
        private sealed record Searched(Dictionary<string, JsonElement> Entries, int WithoutReference, long Total, bool PostedInterest);

        /// <summary>
        /// R25: one search of an account's transactions of a date, for all of its steps of that date, or null when
        /// Fineract does not hold the account. Kept by account and date: the look of R23 searches the date before.
        /// </summary>
        private async Task<Searched?> Search(Step step, DateOnly date)
        {
            var key = (step.Account!.Number.ToString(), date);
            if (_searched.TryGetValue(key, out var known))
            {
                return known;
            }

            var page = await Read($"{AccountPath(step)}/transactions/search?fromDate={Text(date)}&toDate={Text(date)}&dateFormat={DateFormat}&locale={Locale}&limit={SearchLimit}");
            Searched? searched = null;
            if (page is { } found)
            {
                var entries = new Dictionary<string, JsonElement>();
                var without = 0;
                var interest = false;
                if (Json.Property(found, "content") is { ValueKind: JsonValueKind.Array } content)
                {
                    foreach (var entry in content.EnumerateArray())
                    {
                        interest |= Json.Text(Json.Property(entry, "transactionType"), "code") == CodeOf(StepKind.PostInterest) && Json.Bool(entry, "reversed") == false;
                        if (Json.Text(entry, "externalId") is not { } reference || !entries.TryAdd(reference, entry))
                        {
                            without++;
                        }
                    }
                }

                searched = new Searched(entries, without, Json.Long(found, "total") ?? 0, interest);
            }

            _searched[key] = searched;
            return searched;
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
        /// it still lacks. Every date sent is the step's own when it is dated (MG6 R23).
        /// </summary>
        private async Task CarryOut(Step step, DateOnly date, StepState state)
        {
            var day = Text(step.DateIn(date));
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
                    var created = await Write(step, "/clients", Dated(body));
                    _clientIds[customer.Number] = Json.Long(created, "clientId") ?? Json.Long(created, "resourceId")
                        ?? throw Stopped(step, "POST /clients: Fineract's answer names no clientId.", null);
                    break;
                case StepKind.OpenAccount or StepKind.ApplyAccount:
                    var account = step.Account!;
                    if (state == StepState.Missing)
                    {
                        await Write(step, "/savingsaccounts", Dated(new JsonObject
                        {
                            ["clientId"] = _clientIds[account.Customer.Number],
                            ["productId"] = ids.Products[account.Product.ShortName],
                            ["externalId"] = account.Number.ToString(),
                            ["submittedOnDate"] = day,
                        }));
                    }

                    if (step.Kind == StepKind.ApplyAccount)
                    {
                        break;
                    }

                    if (state != StepState.Approved)
                    {
                        await Write(step, $"{AccountPath(step)}?command=approve", Dated(new JsonObject { ["approvedOnDate"] = day }));
                    }

                    await Write(step, $"{AccountPath(step)}?command=activate", Dated(new JsonObject { ["activatedOnDate"] = day }));
                    _opened.Add(account.Number.ToString());
                    break;
                case StepKind.Deposit or StepKind.Withdrawal:
                    var command = step.Kind == StepKind.Deposit ? "deposit" : "withdrawal";
                    await Write(step, $"{AccountPath(step)}/transactions?command={command}", Dated(new JsonObject
                    {
                        ["transactionDate"] = day,
                        ["transactionAmount"] = step.Amount!.ToDecimal(),
                        ["paymentTypeId"] = ids.PaymentType,
                        ["externalId"] = step.Reference,
                    }));
                    break;
                case StepKind.Hold:
                    await Write(step, $"{AccountPath(step)}/transactions?command=holdAmount", Dated(new JsonObject
                    {
                        ["transactionDate"] = day,
                        ["transactionAmount"] = step.Amount!.ToDecimal(),
                        ["reasonForBlock"] = step.Reference,
                        ["externalId"] = step.Reference,
                    }));
                    break;
                case StepKind.Release:
                    await Write(step, $"{TransactionPath(step, step.HoldReference!)}?command=releaseAmount", Dated(new JsonObject
                    {
                        ["externalId"] = step.Reference,
                        ["transactionDate"] = day,
                    }));
                    break;
                case StepKind.TaxNumber:
                    await Write(step, IdentifiersPath(_clientIds[step.Customer!.Number]), new JsonObject
                    {
                        ["documentTypeId"] = ids.TaxNumberType,
                        ["documentKey"] = step.TaxNumber,
                        ["status"] = "Active",
                    });
                    break;
                case StepKind.Block:
                    await Write(step, $"{AccountPath(step)}?command={step.Block!.Command}", new JsonObject { ["reasonForBlock"] = step.Reference });
                    break;
                case StepKind.ChangeRate:
                    await Write(step, ProductPath(step.NewRate!.Value.Product), new JsonObject { ["nominalAnnualInterestRate"] = step.NewRate.Value.Rate, ["locale"] = Locale }, HttpMethod.Put);
                    break;
                case StepKind.Undo:
                    await Write(step, $"{TransactionPath(step, step.Undoes!.Reference)}?command=undo", []);
                    break;
                case StepKind.PostInterest:
                    await Write(step, $"{AccountPath(step)}?command=postInterest", null);
                    break;
                case StepKind.ClosePaid:
                    await Write(step, $"{AccountPath(step)}?command=close", Dated(new JsonObject
                    {
                        ["closedOnDate"] = day,
                        ["withdrawBalance"] = true,
                        ["paymentTypeId"] = ids.PaymentType,
                    }));
                    break;
                case StepKind.Close:
                    await Write(step, $"{AccountPath(step)}?command=close", Dated(new JsonObject { ["closedOnDate"] = day }));
                    break;
                default:
                    throw new InvalidOperationException($"book knows no step {step.Kind}.");
            }
        }

        /// <summary>MG6 R22: a customer's identifiers are named by Fineract's id of the customer alone (LG6 R73).</summary>
        private static string IdentifiersPath(long clientId) => $"/clients/{clientId.ToString(CultureInfo.InvariantCulture)}/identifiers";

        /// <summary>R26: a body with dates or amounts, with the date format and the locale beside them.</summary>
        private static JsonObject Dated(JsonObject body)
        {
            body["dateFormat"] = DateFormat;
            body["locale"] = Locale;
            return body;
        }

        /// <summary>MG6 R22: a product, by the id that the reads of R22 gave.</summary>
        private string ProductPath(Product product) => $"/savingsproducts/{ids.Products[product.ShortName].ToString(CultureInfo.InvariantCulture)}";

        private static string AccountPath(Step step) => $"/savingsaccounts/external-id/{step.Account!.Number}";

        /// <summary>A transaction of the step's account, by the reference it carries into Fineract.</summary>
        private static string TransactionPath(Step step, string reference) => $"{AccountPath(step)}/transactions/external-id/{reference}";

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
        /// R28: sends one write, once: a <c>POST</c>, unless another method is named. A refusal or a failure stops book,
        /// which names the step and, for a refusal, Fineract's error codes. It does not try again.
        /// </summary>
        private async Task<JsonElement> Write(Step step, string path, JsonObject? body, HttpMethod? method = null)
        {
            method ??= HttpMethod.Post;
            FineractResult result;
            try
            {
                result = await client.Send(method, path, body);
            }
            catch (FineractFailure failure)
            {
                throw Stopped(step, $"{failure.Message} Whether Fineract carried it out is not known: the next book looks.", failure);
            }

            return result switch
            {
                Answer answer => answer.Body,
                Refusal refusal => throw Stopped(step, $"{method.Method} {path}: {refusal}", null),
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
            StepKind.Close or StepKind.ClosePaid => $"the closing of the account {step.Account!.Number}",
            StepKind.Block => $"the block of the account {step.Account!.Number}",
            StepKind.ChangeRate => $"the rate of the product {step.NewRate!.Value.Product.ShortName}",
            StepKind.PostInterest => $"the interest of the closed account {step.Account!.Number}",
            StepKind.Undo => $"the undo of {step.Undoes!.Reference} on the account {step.Account!.Number}",
            StepKind.TaxNumber => $"the tax number of the customer {step.Customer!.Number}",
            _ => $"the account {step.Account!.Number}",
        };
    }

    /// <summary>
    /// The fields of one element of Fineract's answer, compared with what the plan gives in order. The first that
    /// differs is kept. A field is named by its path, as <c>legalForm.id</c>.
    /// </summary>
    private sealed class Fields(JsonElement held)
    {
        public Difference? Found { get; private set; }

        /// <summary>As planned when no field differed, different otherwise.</summary>
        public StepLook Look => Found is null ? StepLook.AsPlanned : new StepLook(StepState.Different, Found);

        public static StepLook Different(string field, string planned, string held) =>
            new(StepState.Different, new Difference(field, planned, held));

        public void Long(string path, long planned)
        {
            var (parent, name) = Find(path);
            if (Json.Long(parent, name) != planned)
            {
                Add(path, planned.ToString(CultureInfo.InvariantCulture), parent, name);
            }
        }

        public void Text(string path, string planned)
        {
            var (parent, name) = Find(path);
            if (Json.Text(parent, name) != planned)
            {
                Add(path, planned, parent, name);
            }
        }

        public void Bool(string path, bool planned)
        {
            var (parent, name) = Find(path);
            if (Json.Bool(parent, name) != planned)
            {
                Add(path, planned ? "true" : "false", parent, name);
            }
        }

        public void Date(string path, DateOnly planned)
        {
            var (parent, name) = Find(path);
            if (Json.Date(parent, name) != planned)
            {
                Add(path, planned.ToString(DateFormat, CultureInfo.InvariantCulture), parent, name);
            }
        }

        /// <summary>R26: an amount is read as a decimal from its text, exactly.</summary>
        public void Decimal(string path, decimal planned, string plannedText)
        {
            var (parent, name) = Find(path);
            if (Json.Decimal(parent, name) != planned)
            {
                Add(path, plannedText, parent, name);
            }
        }

        private void Add(string path, string planned, JsonElement? parent, string name) =>
            Found ??= new Difference(path, planned, Json.Held(parent, name));

        /// <summary>The element that holds the last name of the path, and that name.</summary>
        private (JsonElement? Parent, string Name) Find(string path)
        {
            var names = path.Split('.');
            JsonElement? parent = held;
            foreach (var name in names[..^1])
            {
                parent = Json.Property(parent, name);
            }

            return (parent, names[^1]);
        }
    }
}
