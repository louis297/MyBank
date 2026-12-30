using System.Globalization;
using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG2 R12, R18: reads all the load needs from Fineract, before anything is written, and says of every piece
/// whether it is as ruled, missing or different. It compares the fields of R18 and no other, reads a number as a
/// decimal from its text, and reads a date as an array of three numbers or as <c>yyyy-MM-dd</c> text. It writes
/// nothing.
/// </summary>
public static class ReferenceReader
{
    public const string CurrenciesKey = "currencies";
    public const string WorkingDaysKey = "working days";
    public const string HolidaysKey = "holidays";
    public const string OfficesKey = "offices";

    public static async Task<Reading> Read(FineractClient client)
    {
        var configurations = await Get(client, "/configurations");
        var workingDays = await Get(client, "/workingdays");
        var offices = await Get(client, "/offices");
        var holidays = await Get(client, "/holidays?officeId=1");
        var currencies = await Get(client, "/currencies");
        var glAccounts = List(await Get(client, "/glaccounts"), "/glaccounts");
        var components = List(await Get(client, "/taxes/component"), "/taxes/component");
        var groups = List(await Get(client, "/taxes/group"), "/taxes/group");
        var products = List(await Get(client, "/savingsproducts"), "/savingsproducts");

        var pieces = new List<PieceReading> { ReadCurrencies(currencies) };
        var settings = Property(configurations, "globalConfiguration") is { ValueKind: JsonValueKind.Array } list
            ? list.EnumerateArray().ToArray()
            : throw NotOfShape("/configurations");
        pieces.AddRange(ReferenceData.SettingsSwitchedOn.Select(name => ReadSetting(settings, new CheckedSetting(name, true, null), settable: true)));
        pieces.AddRange(ReferenceData.CheckedSettings.Select(setting => ReadSetting(settings, setting, settable: false)));
        pieces.Add(ReadWorkingDays(workingDays));
        pieces.Add(ReadHolidays(holidays));
        pieces.Add(ReadOffices(offices));

        var glPieces = ReferenceData.GlAccounts.Select(account => ReadGlAccount(glAccounts, account)).ToArray();
        pieces.AddRange(glPieces);
        var glIds = IdsOf(glPieces);

        var componentPieces = ReferenceData.TaxComponents.Select(component => ReadTaxComponent(components, component, glIds)).ToArray();
        pieces.AddRange(componentPieces);
        var componentIds = IdsOf(componentPieces);

        var groupPieces = ReferenceData.TaxGroups.Select(group => ReadTaxGroup(groups, group, componentIds)).ToArray();
        pieces.AddRange(groupPieces);
        var groupIds = IdsOf(groupPieces);

        foreach (var product in ReferenceData.Products)
        {
            pieces.Add(await ReadProduct(client, products, product, groupIds));
        }

        var code = await Get(client, ReferenceData.IdentifierCodePath);
        const string TypesPath = ReferenceData.IdentifierCodePath + "/codevalues";
        var types = List(await Get(client, TypesPath), TypesPath);
        pieces.Add(Found(PieceKind.CodeValue, ReferenceData.TaxNumberType, Matching(types, "name", ReferenceData.TaxNumberType), fields => fields.Bool("active", true)));
        var codeId = Property(code, "id") is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var id)
            ? id
            : throw NotOfShape(ReferenceData.IdentifierCodePath);
        return new Reading(pieces, codeId);
    }

    private static async Task<JsonElement> Get(FineractClient client, string path) =>
        await client.Send(HttpMethod.Get, path) switch
        {
            Answer answer => answer.Body,
            Refusal refusal => throw new ToolingException($"Reading GET {path}: {refusal}"),
            _ => throw new InvalidOperationException(),
        };

    private static JsonElement[] List(JsonElement body, string path) =>
        body.ValueKind == JsonValueKind.Array ? [.. body.EnumerateArray()] : throw NotOfShape(path);

    private static ToolingException NotOfShape(string path) =>
        new($"Fineract's answer to GET {path} is not of the shape the LG2 spec gives.");

    private static Dictionary<string, long> IdsOf(IEnumerable<PieceReading> pieces) =>
        pieces.Where(piece => piece.Id is not null).ToDictionary(piece => piece.Key, piece => piece.Id!.Value);

    /// <summary>The elements of a list whose text property <paramref name="name"/> is <paramref name="key"/>.</summary>
    private static JsonElement[] Matching(JsonElement[] list, string name, string key) =>
        [.. list.Where(element => Property(element, name) is { ValueKind: JsonValueKind.String } value && value.GetString() == key)];

    /// <summary>
    /// The piece found under its key: missing when nothing is, different when more than one is, and otherwise
    /// compared field by field.
    /// </summary>
    private static PieceReading Found(PieceKind kind, string key, JsonElement[] matching, Action<Fields> compare, bool settable = false)
    {
        if (matching.Length == 0)
        {
            return new PieceReading(kind, key, PieceState.Missing, [], null, settable);
        }

        if (matching.Length > 1)
        {
            return Different(kind, key, [new Difference("count", "1", Count(matching.Length))], settable);
        }

        var fields = new Fields(matching[0]);
        compare(fields);
        var id = Property(matching[0], "id") is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number)
            ? number
            : (long?)null;
        return Of(kind, key, fields.Differences, id, settable);
    }

    private static PieceReading Of(PieceKind kind, string key, IReadOnlyList<Difference> differences, long? id = null, bool settable = false) =>
        differences.Count == 0
            ? new PieceReading(kind, key, PieceState.AsRuled, [], id, settable)
            : new PieceReading(kind, key, PieceState.Different, differences, id, settable);

    private static PieceReading Different(PieceKind kind, string key, IReadOnlyList<Difference> differences, bool settable = false) =>
        new(kind, key, PieceState.Different, differences, null, settable);

    private static string Count(int count) => count.ToString(CultureInfo.InvariantCulture);

    private static PieceReading ReadCurrencies(JsonElement body)
    {
        var ruled = CurrencyTable.All.Select(currency => currency.Code).ToArray();
        var differences = new List<Difference>();
        if (Property(body, "selectedCurrencyOptions") is not { ValueKind: JsonValueKind.Array } selected)
        {
            differences.Add(new Difference("selectedCurrencyOptions", string.Join(", ", ruled), Fields.Nothing));
        }
        else
        {
            var held = selected.EnumerateArray().Select(currency => Property(currency, "code")?.ToString() ?? Fields.Nothing).ToArray();
            if (!held.Order(StringComparer.Ordinal).SequenceEqual(ruled.Order(StringComparer.Ordinal)))
            {
                differences.Add(new Difference("selectedCurrencyOptions", string.Join(", ", ruled), string.Join(", ", held)));
            }
        }

        return Of(PieceKind.Currencies, CurrenciesKey, differences, settable: true);
    }

    private static PieceReading ReadSetting(JsonElement[] settings, CheckedSetting setting, bool settable)
    {
        var matching = Matching(settings, "name", setting.Name);
        if (matching.Length == 0)
        {
            return Different(PieceKind.Setting, setting.Name, [new Difference("name", setting.Name, Fields.Nothing)]);
        }

        // A setting the load sets is set only when Fineract lists it once.
        return Found(PieceKind.Setting, setting.Name, matching, fields =>
        {
            fields.Bool("enabled", setting.Enabled);
            if (setting.Value is { } value)
            {
                fields.Number("value", value);
            }
        }, settable && matching.Length == 1);
    }

    private static PieceReading ReadWorkingDays(JsonElement body)
    {
        var fields = new Fields(body);
        fields.Text("recurrence", ReferenceData.WorkingDays);
        return Of(PieceKind.WorkingDays, WorkingDaysKey, fields.Differences);
    }

    private static PieceReading ReadHolidays(JsonElement body)
    {
        var holidays = List(body, "/holidays?officeId=1");
        return Of(PieceKind.Holidays, HolidaysKey, holidays.Length == 0 ? [] : [new Difference("count", "0", Count(holidays.Length))]);
    }

    private static PieceReading ReadOffices(JsonElement body)
    {
        var offices = List(body, "/offices");
        if (offices.Length != 1)
        {
            return Different(PieceKind.Offices, OfficesKey, [new Difference("count", "1", Count(offices.Length))]);
        }

        var fields = new Fields(offices[0]);
        fields.Number("id", ReferenceData.OfficeId);
        fields.Date("openingDate", ReferenceData.OfficeOpeningDate);
        return Of(PieceKind.Offices, OfficesKey, fields.Differences);
    }

    private static PieceReading ReadGlAccount(JsonElement[] list, GlAccount account) =>
        Found(PieceKind.GlAccount, account.Code, Matching(list, "glCode", account.Code), fields =>
        {
            fields.Text("name", account.Name);
            fields.Number("type.id", (int)account.Type);
            fields.Number("usage.id", 1);
            fields.Bool("manualEntriesAllowed", false);
            fields.Bool("disabled", false);
        });

    private static PieceReading ReadTaxComponent(JsonElement[] list, TaxComponent component, Dictionary<string, long> glIds) =>
        Found(PieceKind.TaxComponent, component.Name, Matching(list, "name", component.Name), fields =>
        {
            fields.Number("percentage", component.Percentage);
            fields.Id("creditAccount.id", glIds, component.CreditAccount);
            fields.Date("startDate", component.StartDate);
        });

    private static PieceReading ReadTaxGroup(JsonElement[] list, TaxGroup group, Dictionary<string, long> componentIds) =>
        Found(PieceKind.TaxGroup, group.Name, Matching(list, "name", group.Name), fields =>
        {
            if (fields.Count("taxAssociations", 1))
            {
                fields.Id("taxAssociations[0].taxComponent.id", componentIds, group.Component);
                fields.Date("taxAssociations[0].startDate", group.StartDate);
            }
        });

    private static async Task<PieceReading> ReadProduct(
        FineractClient client, JsonElement[] list, Product product, Dictionary<string, long> groupIds)
    {
        var matching = Matching(list, "shortName", product.ShortName);
        if (matching.Length == 1 && Property(matching[0], "id") is { ValueKind: JsonValueKind.Number } id)
        {
            matching = [await Get(client, $"/savingsproducts/{id.GetRawText()}")];
        }

        return Found(PieceKind.Product, product.ShortName, matching, fields =>
        {
            fields.Text("name", product.Name);
            fields.Text("currency.code", product.Currency);
            fields.Number("currency.decimalPlaces", product.DecimalPlaces);
            fields.Absent("currency.inMultiplesOf");
            fields.Number("nominalAnnualInterestRate", product.NominalAnnualInterestRate);
            fields.Number("interestCompoundingPeriodType.id", ReferenceData.ProductTerms.InterestCompoundingPeriodType);
            fields.Number("interestPostingPeriodType.id", ReferenceData.ProductTerms.InterestPostingPeriodType);
            fields.Number("interestCalculationType.id", ReferenceData.ProductTerms.InterestCalculationType);
            fields.Number("interestCalculationDaysInYearType.id", ReferenceData.ProductTerms.InterestCalculationDaysInYearType);
            fields.Number("accountingRule.id", ReferenceData.ProductTerms.AccountingRule);
            fields.Bool("withHoldTax", product.TaxGroup is not null);
            if (product.TaxGroup is { } group)
            {
                fields.Id("taxGroup.id", groupIds, group);
            }
            else
            {
                fields.Absent("taxGroup");
            }

            fields.Bool("allowOverdraft", false);
            fields.Bool("enforceMinRequiredBalance", false);
            fields.Bool("lienAllowed", false);
            fields.Bool("withdrawalFeeForTransfers", false);
            fields.Bool("isDormancyTrackingActive", false);
            fields.Count("charges", 0);
            foreach (var (mapping, code) in product.Mappings)
            {
                fields.Text($"accountingMappings.{mapping.AnswerField}.glCode", code);
            }
        });
    }

    /// <summary>The property of that name, when the element is an object that has it and it is not null.</summary>
    private static JsonElement? Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value
            : null;

    /// <summary>
    /// The fields of one element of Fineract's answer, compared one by one with what the rules give. A field is
    /// named by its path, as <c>currency.code</c> or <c>taxAssociations[0].startDate</c>.
    /// </summary>
    private sealed class Fields(JsonElement root)
    {
        public const string Nothing = "nothing";

        public List<Difference> Differences { get; } = [];

        public void Text(string path, string ruled)
        {
            var held = Find(path);
            if (held is not { ValueKind: JsonValueKind.String } text || text.GetString() != ruled)
            {
                Add(path, ruled, held);
            }
        }

        public void Number(string path, decimal ruled)
        {
            var held = Find(path);
            if (held is not { ValueKind: JsonValueKind.Number } number || !number.TryGetDecimal(out var value) || value != ruled)
            {
                Add(path, ruled.ToString(CultureInfo.InvariantCulture), held);
            }
        }

        public void Bool(string path, bool ruled)
        {
            var held = Find(path);
            if (held?.ValueKind != (ruled ? JsonValueKind.True : JsonValueKind.False))
            {
                Add(path, ruled ? "true" : "false", held);
            }
        }

        public void Date(string path, DateOnly ruled)
        {
            var held = Find(path);
            if (ReadDate(held) != ruled)
            {
                Add(path, ruled.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), held);
            }
        }

        /// <summary>The field is absent, or null.</summary>
        public void Absent(string path)
        {
            if (Find(path) is { } held)
            {
                Add(path, Nothing, held);
            }
        }

        /// <summary>The field is the id Fineract gave the piece of key <paramref name="key"/>.</summary>
        public void Id(string path, Dictionary<string, long> ids, string key)
        {
            if (!ids.TryGetValue(key, out var id))
            {
                Add(path, $"the id of {key}, which Fineract does not hold once", Find(path));
                return;
            }

            var held = Find(path);
            if (held is not { ValueKind: JsonValueKind.Number } number || !number.TryGetInt64(out var value) || value != id)
            {
                Add(path, $"{id.ToString(CultureInfo.InvariantCulture)}, the id of {key}", held);
            }
        }

        /// <summary>The field is a list of <paramref name="count"/> entries. Says whether it is.</summary>
        public bool Count(string path, int count)
        {
            var held = Find(path);
            if (held is { ValueKind: JsonValueKind.Array } list && list.GetArrayLength() == count)
            {
                return true;
            }

            var ruled = count == 1 ? "1 entry" : $"{count.ToString(CultureInfo.InvariantCulture)} entries";
            Differences.Add(new Difference(path, ruled, held is { ValueKind: JsonValueKind.Array } array
                ? $"{array.GetArrayLength().ToString(CultureInfo.InvariantCulture)} entries: {array.GetRawText()}"
                : Held(held)));
            return false;
        }

        private void Add(string path, string ruled, JsonElement? held) => Differences.Add(new Difference(path, ruled, Held(held)));

        private static string Held(JsonElement? held) => held switch
        {
            null => Nothing,
            { ValueKind: JsonValueKind.String } text => text.GetString()!,
            { } other => other.GetRawText(),
        };

        private JsonElement? Find(string path)
        {
            JsonElement? current = root;
            foreach (var segment in path.Split('.'))
            {
                var bracket = segment.IndexOf('[', StringComparison.Ordinal);
                var name = bracket < 0 ? segment : segment[..bracket];
                current = current is { } element ? Property(element, name) : null;
                if (bracket >= 0 && current is { } list)
                {
                    var index = int.Parse(segment[(bracket + 1)..^1], CultureInfo.InvariantCulture);
                    current = list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > index ? list[index] : null;
                }
            }

            return current;
        }

        private static DateOnly? ReadDate(JsonElement? held)
        {
            switch (held)
            {
                case { ValueKind: JsonValueKind.String } text:
                    return DateOnly.TryParseExact(text.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                        ? date
                        : null;
                case { ValueKind: JsonValueKind.Array } array when array.GetArrayLength() == 3
                    && array.EnumerateArray().All(part => part.ValueKind == JsonValueKind.Number && part.TryGetInt32(out _)):
                    try
                    {
                        return new DateOnly(array[0].GetInt32(), array[1].GetInt32(), array[2].GetInt32());
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        return null;
                    }

                default:
                    return null;
            }
        }
    }
}
