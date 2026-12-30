using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG2 R11 to R19: the load, one operation of the tooling. It reads every piece first (R12), and then writes
/// what is missing, in the order of R14, one request for each piece. It writes one line for each piece it created
/// or set, naming it by its key. It reads no clock but the client's time limit and draws no random number.
/// </summary>
public static class ReferenceLoad
{
    private const string Locale = "en";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Loads the reference data and gives back how many pieces it created or set.</summary>
    public static async Task<int> Run(FineractClient client, TextWriter output)
    {
        var reading = await ReferenceReader.Read(client);
        var refused = reading.Refused.ToArray();
        if (refused.Length > 0)
        {
            throw new ToolingException(Refusal(refused));
        }

        var changes = 0;

        void Changed(string line)
        {
            output.WriteLine(line);
            changes++;
        }

        foreach (var name in ReferenceData.SettingsSwitchedOn)
        {
            if (reading[PieceKind.Setting, name] is { State: PieceState.Different, Settable: true })
            {
                await Write(client, HttpMethod.Put, $"/configurations/name/{name}", new JsonObject { ["enabled"] = true }, $"the setting {name}");
                Changed($"Switched on the setting {name}.");
            }
        }

        if (reading[PieceKind.Currencies, ReferenceReader.CurrenciesKey].State == PieceState.Different)
        {
            var codes = CurrencyTable.All.Select(currency => currency.Code).ToArray();
            await Write(client, HttpMethod.Put, "/currencies", new JsonObject { ["currencies"] = new JsonArray([.. codes.Select(code => JsonValue.Create(code))]) }, "the selection of currencies");
            Changed($"Selected the currencies {string.Join(" and ", codes)}.");
        }

        var glIds = Ids(reading, PieceKind.GlAccount);
        foreach (var account in ReferenceData.GlAccounts.Where(account => IsMissing(reading, PieceKind.GlAccount, account.Code)))
        {
            glIds[account.Code] = await Create(client, "/glaccounts", $"the GL account {account.Code}", new JsonObject
            {
                ["glCode"] = account.Code,
                ["name"] = account.Name,
                ["type"] = (int)account.Type,
                ["usage"] = 1,
                ["manualEntriesAllowed"] = false,
            });
            Changed($"Created the GL account {account.Code}, {account.Name}.");
        }

        var componentIds = Ids(reading, PieceKind.TaxComponent);
        foreach (var component in ReferenceData.TaxComponents.Where(component => IsMissing(reading, PieceKind.TaxComponent, component.Name)))
        {
            componentIds[component.Name] = await Create(client, "/taxes/component", $"the tax component {component.Name}", new JsonObject
            {
                ["name"] = component.Name,
                ["percentage"] = component.Percentage,
                ["creditAccountType"] = (int)GlAccountType.Liability,
                ["creditAccountId"] = glIds[component.CreditAccount],
                ["startDate"] = Date(component.StartDate),
                ["dateFormat"] = DateFormat,
                ["locale"] = Locale,
            });
            Changed($"Created the tax component {component.Name}.");
        }

        var groupIds = Ids(reading, PieceKind.TaxGroup);
        foreach (var group in ReferenceData.TaxGroups.Where(group => IsMissing(reading, PieceKind.TaxGroup, group.Name)))
        {
            groupIds[group.Name] = await Create(client, "/taxes/group", $"the tax group {group.Name}", new JsonObject
            {
                ["name"] = group.Name,
                ["taxComponents"] = new JsonArray(new JsonObject
                {
                    ["taxComponentId"] = componentIds[group.Component],
                    ["startDate"] = Date(group.StartDate),
                }),
                ["dateFormat"] = DateFormat,
                ["locale"] = Locale,
            });
            Changed($"Created the tax group {group.Name}.");
        }

        foreach (var product in ReferenceData.Products.Where(product => IsMissing(reading, PieceKind.Product, product.ShortName)))
        {
            var body = new JsonObject
            {
                ["name"] = product.Name,
                ["shortName"] = product.ShortName,
                ["currencyCode"] = product.Currency,
                ["digitsAfterDecimal"] = product.DecimalPlaces,
                ["nominalAnnualInterestRate"] = product.NominalAnnualInterestRate,
                ["interestCompoundingPeriodType"] = ReferenceData.ProductTerms.InterestCompoundingPeriodType,
                ["interestPostingPeriodType"] = ReferenceData.ProductTerms.InterestPostingPeriodType,
                ["interestCalculationType"] = ReferenceData.ProductTerms.InterestCalculationType,
                ["interestCalculationDaysInYearType"] = ReferenceData.ProductTerms.InterestCalculationDaysInYearType,
                ["accountingRule"] = ReferenceData.ProductTerms.AccountingRule,
            };
            foreach (var (mapping, code) in product.Mappings)
            {
                body[mapping.RequestField] = glIds[code];
            }

            if (product.TaxGroup is { } group)
            {
                body["withHoldTax"] = true;
                body["taxGroupId"] = groupIds[group];
            }

            body["locale"] = Locale;
            await Create(client, "/savingsproducts", $"the product {product.ShortName}", body);
            Changed($"Created the product {product.ShortName}, {product.Name}.");
        }

        if (IsMissing(reading, PieceKind.CodeValue, ReferenceData.TaxNumberType))
        {
            await Write(client, HttpMethod.Post, $"/codes/{reading.IdentifierCodeId.ToString(CultureInfo.InvariantCulture)}/codevalues", new JsonObject
            {
                ["name"] = ReferenceData.TaxNumberType,
                ["position"] = ReferenceData.TaxNumberTypePosition,
                ["isActive"] = true,
            }, $"the code value {ReferenceData.TaxNumberType}");
            Changed($"Created the code value {ReferenceData.TaxNumberType} of the code {ReferenceData.IdentifierCode}.");
        }

        return changes;
    }

    /// <summary>R13: every difference, by piece and field, and the way on.</summary>
    private static string Refusal(IEnumerable<PieceReading> refused)
    {
        var lines = new List<string> { "Fineract holds reference data that differs from the rules. Nothing was written." };
        lines.AddRange(
            from piece in refused
            from difference in piece.Differences
            select $"{Describe(piece.Kind)} {piece.Key}, {difference}.");
        lines.Add("The load never changes what exists. remove, start and load give a Fineract the rules fit.");
        return string.Join(Environment.NewLine, lines);
    }

    private static string Describe(PieceKind kind) => kind switch
    {
        PieceKind.Currencies => "The selection of",
        PieceKind.Setting => "The setting",
        PieceKind.WorkingDays or PieceKind.Holidays or PieceKind.Offices => "The",
        PieceKind.GlAccount => "The GL account",
        PieceKind.TaxComponent => "The tax component",
        PieceKind.TaxGroup => "The tax group",
        PieceKind.CodeValue => "The code value",
        _ => "The product",
    };

    private static bool IsMissing(Reading reading, PieceKind kind, string key) => reading[kind, key].State == PieceState.Missing;

    private static Dictionary<string, long> Ids(Reading reading, PieceKind kind) =>
        reading.Of(kind).Where(piece => piece.Id is not null).ToDictionary(piece => piece.Key, piece => piece.Id!.Value);

    /// <summary>R18: a date as <c>yyyy-MM-dd</c> text, sent with <c>dateFormat</c> and <c>locale</c> beside it.</summary>
    private static string Date(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>Sends one create and gives back the id of what it created.</summary>
    private static async Task<long> Create(FineractClient client, string path, string piece, JsonObject body)
    {
        var answer = await Write(client, HttpMethod.Post, path, body, piece);
        return answer.TryGetProperty("resourceId", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value)
            ? value
            : throw Stopped(piece, $"POST {path}: Fineract's answer names no resourceId.", null);
    }

    /// <summary>
    /// R15: sends one write, once. A refusal or a failure stops the load and names the piece it was writing and,
    /// for a refusal, Fineract's error codes. What was created before it stays.
    /// </summary>
    private static async Task<JsonElement> Write(FineractClient client, HttpMethod method, string path, JsonObject body, string piece)
    {
        FineractResult result;
        try
        {
            result = await client.Send(method, path, body);
        }
        catch (FineractFailure failure)
        {
            throw Stopped(piece, failure.Message, failure);
        }

        return result switch
        {
            Answer answer => answer.Body,
            Refusal refusal => throw Stopped(piece, $"{method.Method} {path}: {refusal}", null),
            _ => throw new InvalidOperationException(),
        };
    }

    private static ToolingException Stopped(string piece, string why, Exception? inner) => new(
        $"The load stopped while it wrote {piece}. {why}{Environment.NewLine}" +
        "What it created before stays. The next load finds it and goes on with the rest.",
        inner);
}
