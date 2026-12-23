using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH10 R36 and R38: what the check for breaking changes finds, and what it does not. Each test gives it two made-up
/// descriptions that differ in one thing. Both are the real description with the made-up routes, whose request and whose
/// response each have the fields <c>code</c>, <c>count</c>, <c>size</c>, <c>scheme</c> and <c>tags</c>, with a limit of every kind.
/// </summary>
public sealed class BreakingChangeTests
{
    private const string Request = "ThingInstruction";
    private const string Response = "ThingAnswer";
    private const string InRequest = "components/schemas/ThingInstruction/properties/";
    private const string InResponse = "components/schemas/ThingAnswer/properties/";

    private JsonObject _base = null!;

    [OneTimeSetUp]
    public void ReadTheBase()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        _base = Description.Read(copy.Root, ContractCopy.Description).Json!;
        foreach (var schema in new[] { Request, Response })
        {
            var fields = MadeUp.Schema(_base, schema)["properties"]!.AsObject();
            fields["code"] = JsonNode.Parse("""{ "type": "string", "minLength": 2, "maxLength": 35, "pattern": "^[a-z]+$" }""");
            fields["count"] = JsonNode.Parse("""{ "type": "integer", "minimum": 1, "maximum": 10 }""");
            fields["size"] = JsonNode.Parse("""{ "type": "string", "enum": ["small", "large"] }""");
            fields["scheme"] = JsonNode.Parse("""{ "type": "string", "const": "bank" }""");
            fields["free"] = JsonNode.Parse("""{ "type": "string" }""");
            fields["tags"] = JsonNode.Parse("""{ "type": "array", "minItems": 1, "maxItems": 5, "items": { "type": "string", "maxLength": 10 } }""");
        }
    }

    /// <summary>One row for each finding: its name, where it is, a word that it says, the change, and what the landed description has first.</summary>
    private static IEnumerable<TestCaseData> Breaking()
    {
        const string get = MadeUp.GetPlace;
        const string post = MadeUp.PostPlace;

        // Operations, and an operation that both have.
        yield return Case("an operation gone", post, "gone", json => Item(json).Remove("post"));
        yield return Case("another operationId", get, "listThings", json => MadeUp.Get(json)["operationId"] = "listThings");
        yield return Case("a parameter gone", $"{get}/parameters/fromDate", "gone", json => Parameters(json).RemoveAt(1));
        yield return Case("a parameter in another place", $"{get}/parameters/fromDate", "gone", json => Parameters(json)[1]!["in"] = "header");
        yield return Case("a new parameter that must be there", $"{get}/parameters/toDate", "must", json => Parameters(json).Add(Parameter(required: true)));
        yield return Case("a parameter that may no longer be left out", $"{get}/parameters/fromDate", "must", json => Parameters(json)[1]!["required"] = true);
        yield return Case("a request body that must now be there", $"{post}/requestBody", "must", _ => { }, json => MadeUp.Post(json)["requestBody"]!.AsObject().Remove("required"));
        yield return Case("a media type of a request gone", $"{post}/requestBody/content/text/plain", "gone", _ => { }, json => MadeUp.Post(json)["requestBody"]!["content"]!["text/plain"] = new JsonObject());
        yield return Case("a media type of a response gone", $"{get}/responses/200/content/text/plain", "gone", _ => { }, json => MadeUp.Get(json)["responses"]!["200"]!["content"]!["text/plain"] = new JsonObject());
        yield return Case("a status gone", $"{get}/responses/202", "gone", _ => { }, json => MadeUp.Get(json)["responses"]!["202"] = new JsonObject());
        yield return Case("the default response gone", $"{get}/responses/default", "gone", json => MadeUp.Get(json)["responses"]!.AsObject().Remove("default"));
        yield return Case("a header of a response gone", $"{get}/responses/200/headers/Cache-Control", "gone", json => MadeUp.Get(json)["responses"]!["200"]!["headers"]!.AsObject().Remove("Cache-Control"));

        // A request.
        yield return Case("request: a field gone", InRequest + "note", "gone", json => Fields(json, Request).Remove("note"));
        yield return Case("request: a new field that must be there", InRequest + "colour", "must", json =>
        {
            Fields(json, Request)["colour"] = new JsonObject { ["type"] = "string" };
            Required(json, Request).Add("colour");
        });
        yield return Case("request: a field that may no longer be left out", InRequest + "note", "must", json => Required(json, Request).Add("note"));
        yield return Case("request: another type", InRequest + "count", "string", json => Fields(json, Request)["count"]!["type"] = "string");
        yield return Limit(Request, "code", "maxLength", 34);
        yield return Limit(Request, "free", "maxLength", 34);
        yield return Limit(Request, "tags", "maxItems", 4);
        yield return Limit(Request, "count", "maximum", 9);
        yield return Limit(Request, "code", "minLength", 3);
        yield return Limit(Request, "free", "minLength", 1);
        yield return Limit(Request, "tags", "minItems", 2);
        yield return Limit(Request, "count", "minimum", 2);
        yield return Limit(Request, "code", "pattern", "^[a-y]+$");
        yield return Limit(Request, "free", "pattern", "^[a-z]+$");
        yield return Case("request: a value of an enum gone", InRequest + "size", "large", json => Fields(json, Request)["size"]!["enum"] = new JsonArray("small"));
        yield return Case("request: a new enum", InRequest + "free", "enum", json => Fields(json, Request)["free"]!["enum"] = new JsonArray("small"));
        yield return Limit(Request, "free", "const", "bank");
        yield return Limit(Request, "scheme", "const", "client");
        yield return Case("request: closed where it was not", $"components/schemas/{Request}", "additionalProperties", _ => { }, json => MadeUp.Schema(json, Request).Remove("additionalProperties"));
        yield return Case("request: a limit of the items of an array", InRequest + "tags/items", "maxLength", json => Fields(json, Request)["tags"]!["items"]!["maxLength"] = 9);

        // A response.
        yield return Case("response: a field gone", InResponse + "code", "gone", json => Fields(json, Response).Remove("code"));
        yield return Case("response: a field that was always there gone", InResponse + "thingId", "gone", json =>
        {
            Fields(json, Response).Remove("thingId");
            Required(json, Response).RemoveAt(0);
        });
        yield return Case("response: a field that may now be left out", InResponse + "thingId", "required", json => Required(json, Response).RemoveAt(0));
        yield return Case("response: another type", InResponse + "count", "string", json => Fields(json, Response)["count"]!["type"] = "string");
        yield return Limit(Response, "code", "maxLength", 36);
        yield return Limit(Response, "code", "maxLength", null);
        yield return Limit(Response, "tags", "maxItems", 6);
        yield return Limit(Response, "count", "maximum", 11);
        yield return Limit(Response, "code", "minLength", 1);
        yield return Limit(Response, "code", "minLength", null);
        yield return Limit(Response, "tags", "minItems", 0);
        yield return Limit(Response, "count", "minimum", 0);
        yield return Limit(Response, "code", "pattern", "^[a-z0-9]+$");
        yield return Limit(Response, "code", "pattern", null);
        yield return Case("response: a new value of an enum", InResponse + "size", "huge", json => Fields(json, Response)["size"]!["enum"]!.AsArray().Add("huge"));
        yield return Limit(Response, "size", "enum", null);
        yield return Limit(Response, "scheme", "const", "client");
        yield return Limit(Response, "scheme", "const", null);
        yield return Case("response: a value of an open enumeration gone", InResponse + "status", "rejected", json => Fields(json, Response)["status"]!["x-extensible-enum"] = new JsonArray("accepted"));
        yield return Case("response: open where it was closed", InResponse + "size", "x-extensible-enum", json =>
        {
            Fields(json, Response)["size"]!.AsObject().Remove("enum");
            Fields(json, Response)["size"]!["x-extensible-enum"] = new JsonArray("small", "large", "huge");
        });
        yield return Case("response: a limit of the items of an array", InResponse + "tags/items", "maxLength", json => Fields(json, Response)["tags"]!["items"]!["maxLength"] = 11);

        // Error kinds and credentials.
        yield return Case("an error kind gone", "x-error-kinds/feedStopped", "gone", json => json["x-error-kinds"]!.AsObject().Remove("feedStopped"));
        yield return Case("a status of an error kind gone", "x-error-kinds/invalidRequest", "413", json => json["x-error-kinds"]!["invalidRequest"] = new JsonArray(400, 415));
        yield return Case("an error kind with no status left", "x-error-kinds/feedStopped", "503", json => json["x-error-kinds"]!["feedStopped"] = new JsonArray());
        yield return Case("an error kind with another status", "x-error-kinds/feedStopped", "503", json => json["x-error-kinds"]!["feedStopped"] = new JsonArray(500));
        yield return Case("another first status of an error kind", "x-error-kinds/unknownRoute", "405", json => json["x-error-kinds"]!["unknownRoute"] = new JsonArray(405, 404));
        yield return Case("another security scheme", "components/securitySchemes", "credential", json => json["components"]!["securitySchemes"]!["credential"]!["scheme"] = "basic");
        yield return Case("another security", "security", "credential", json => json["security"]!.AsArray().Add(new JsonObject()));
    }

    /// <summary>What a later version of the same major version may do (ADR 0006 point 16), and what is a text for a person.</summary>
    private static IEnumerable<TestCaseData> Compatible()
    {
        yield return Fine("nothing", _ => { });
        yield return Fine("a new route", json => json["paths"]!["/v1/things"] = Item(json).DeepClone());
        yield return Fine("a new method", _ => { }, json => Item(json).Remove("post"));
        yield return Fine("a new parameter that may be left out", json => Parameters(json).Add(Parameter(required: false)));
        yield return Fine("a parameter that may now be left out", _ => { }, json => Parameters(json)[1]!["required"] = true);
        yield return Fine("a new field of a request that may be left out", json => Fields(json, Request)["colour"] = new JsonObject { ["type"] = "string", ["maxLength"] = 10 });
        yield return Fine("a field of a request that may now be left out", json => Required(json, Request).RemoveAt(0));
        yield return Fine("a new field of a response", json => Fields(json, Response)["colour"] = new JsonObject { ["type"] = "string", ["maxLength"] = 10 });
        yield return Fine("a field of a response that is now always there", json => Required(json, Response).Add("code"));
        yield return Fine("a new value of an open enumeration", json => Fields(json, Response)["status"]!["x-extensible-enum"]!.AsArray().Add("pending"));
        yield return Fine("a new error kind", json => json["x-error-kinds"]!["tooManyRequests"] = new JsonArray(429));
        yield return Fine("the first status of an error kind", _ => { }, json => json["x-error-kinds"]!["unavailable"] = new JsonArray());
        yield return Fine("a new status of an error kind", json => json["x-error-kinds"]!["unavailable"] = new JsonArray(503, 504));
        yield return Fine("a new header of a response", json => MadeUp.Get(json)["responses"]!["200"]!["headers"]!["Retry-After"] = new JsonObject());
        foreach (var (field, keyword, wider) in new (string, string, JsonNode?)[]
                 {
                     ("code", "maxLength", 36), ("code", "maxLength", null), ("tags", "maxItems", 6), ("count", "maximum", 11), ("code", "minLength", 1),
                     ("code", "minLength", null), ("tags", "minItems", 0), ("count", "minimum", 0), ("code", "pattern", null), ("size", "enum", null), ("scheme", "const", null),
                 })
        {
            yield return Fine($"request: {field}, {keyword} {wider?.ToString() ?? "gone"}", json => Set(Fields(json, Request)[field]!.AsObject(), keyword, wider));
        }

        yield return Fine("request: a new value of an enum", json => Fields(json, Request)["size"]!["enum"]!.AsArray().Add("huge"));
        yield return Fine("request: open where it was closed", json => MadeUp.Schema(json, Request).Remove("additionalProperties"));
        foreach (var (field, keyword, stronger) in new (string, string, JsonNode?)[]
                 {
                     ("code", "maxLength", 34), ("free", "maxLength", 34), ("tags", "maxItems", 4), ("count", "maximum", 9), ("code", "minLength", 3), ("free", "minLength", 1),
                     ("tags", "minItems", 2), ("count", "minimum", 2), ("free", "pattern", "^[a-z]+$"), ("free", "const", "bank"),
                 })
        {
            yield return Fine($"response: {field}, {keyword} {stronger}", json => Set(Fields(json, Response)[field]!.AsObject(), keyword, stronger?.DeepClone()));
        }

        yield return Fine("response: a value of an enum gone", json => Fields(json, Response)["size"]!["enum"] = new JsonArray("small"));
        yield return Fine("another description, summary and origin", json =>
        {
            json["info"]!["summary"] = "Another summary.";
            json["components"]!["securitySchemes"]!["credential"]!["description"] = "Another text.";
            MadeUp.Get(json)["description"] = "Another text.";
            Parameters(json)[1]!["description"] = "Another text.";
            MadeUp.Schema(json, Request)["description"] = "Another text.";
            var amount = MadeUp.Field(json, Request, "amount");
            (amount["description"], amount["x-origin"]) = ("Another text.", "bank");
            amount.Remove("x-iso20022");
        });
        yield return Fine(
            "other elements of a document",
            json => MadeUp.Get(json)["responses"]!["200"]!["content"]!["application/xml"] = Paper("camt.053.001.09", "Stmt/Id"),
            json => MadeUp.Get(json)["responses"]!["200"]!["content"]!["application/xml"] = Paper("camt.053.001.08", "Stmt/Id", "Stmt/CreDtTm"));

        static JsonObject Paper(string message, params string[] elements) => new()
        {
            ["x-iso20022-message"] = message,
            ["x-iso20022-elements"] = new JsonArray([.. elements.Select(element => (JsonNode)element)]),
        };
    }

    [TestCaseSource(nameof(Breaking))]
    public void A_change_that_breaks_a_client_is_found_once_with_its_place(string place, string word, Action<JsonObject> change, Action<JsonObject> before)
    {
        var findings = Find(change, before);

        Assert.That(findings.Select(finding => finding.Place), Is.EqualTo(new[] { place }), string.Join("\n", findings));
        Assert.That(findings[0].What, Does.Contain(word));
    }

    [TestCaseSource(nameof(Compatible))]
    public void A_change_that_breaks_no_client_is_not_found(Action<JsonObject> change, Action<JsonObject> before) =>
        Assert.That(Find(change, before), Is.Empty);

    [Test]
    public void A_change_that_a_request_reaches_through_references_is_found_once_at_the_schema()
    {
        // Each request reaches it, through one reference and through more, and so does each response that has an id.
        Assert.That(Find(json => MadeUp.Schema(json, "Id")["maxLength"] = 34).Select(finding => finding.Place), Is.EqualTo(new[] { "components/schemas/Id" }));
        Assert.That(Find(json => MadeUp.Schema(json, "ThingNote").Remove("properties")).Select(finding => finding.Place), Is.EqualTo(new[] { "components/schemas/ThingNote/properties/text" }));
    }

    [TestCase(34, "request")]
    [TestCase(36, "response")]
    public void A_schema_that_a_request_and_a_response_reach_is_held_to_both(int maxLength, string side)
    {
        var findings = Find(json => MadeUp.Schema(json, "Id")["maxLength"] = maxLength);

        Assert.That(findings.Select(finding => finding.Place), Is.EqualTo(new[] { "components/schemas/Id" }));
        Assert.That(findings[0].What, Does.Contain(side));
    }

    [Test]
    public void A_limit_beside_a_reference_and_the_same_limit_behind_one_are_the_same()
    {
        Assert.That(Find(json => NoteText(json, 140)), Is.Empty);

        Assert.That(Find(json => NoteText(json, 139)).Select(finding => finding.Place), Is.EqualTo(new[] { "components/schemas/ThingNote/properties/text" }));

        static void NoteText(JsonObject json, int maxLength)
        {
            var text = MadeUp.Schema(json, "Text").DeepClone();
            text["maxLength"] = maxLength;
            json["components"]!["schemas"]!["NoteText"] = text;
            var field = MadeUp.Field(json, "ThingNote", "text");
            field["$ref"] = "#/components/schemas/NoteText";
            field.Remove("maxLength");
        }
    }

    [Test]
    public void A_schema_that_holds_itself_is_read_once()
    {
        var findings = Find(
            json =>
            {
                Reply(json);
                MadeUp.Field(json, "ThingNote", "text")["maxLength"] = 139;
            },
            Reply);

        Assert.That(findings, Has.Count.EqualTo(1));

        static void Reply(JsonObject json) => Fields(json, "ThingNote")["reply"] = new JsonObject { ["$ref"] = "#/components/schemas/ThingNote" };
    }

    private IReadOnlyList<(string Place, string What)> Find(Action<JsonObject> change, Action<JsonObject>? before = null)
    {
        var (landed, described) = (_base.DeepClone().AsObject(), _base.DeepClone().AsObject());
        before?.Invoke(landed);
        change(described);
        return ChangeCheck.Find(landed, described);
    }

    private static TestCaseData Case(string name, string place, string word, Action<JsonObject> change, Action<JsonObject>? before = null) =>
        new TestCaseData(place, word, change, before ?? (_ => { })).SetArgDisplayNames(name);

    private static TestCaseData Fine(string name, Action<JsonObject> change, Action<JsonObject>? before = null) =>
        new TestCaseData(change, before ?? (_ => { })).SetArgDisplayNames(name);

    private static TestCaseData Limit(string schema, string field, string keyword, JsonNode? value) => Case(
        $"{(schema == Request ? "request" : "response")}: {field}, {keyword} {value?.ToString() ?? "gone"}",
        $"components/schemas/{schema}/properties/{field}",
        keyword,
        json => Set(Fields(json, schema)[field]!.AsObject(), keyword, value?.DeepClone()));

    private static void Set(JsonObject schema, string keyword, JsonNode? value)
    {
        if (value is null)
        {
            schema.Remove(keyword);
        }
        else
        {
            schema[keyword] = value.DeepClone();
        }
    }

    private static JsonObject Item(JsonObject json) => json["paths"]![MadeUp.Path]!.AsObject();

    private static JsonArray Parameters(JsonObject json) => MadeUp.Get(json)["parameters"]!.AsArray();

    private static JsonObject Parameter(bool required) => new() { ["name"] = "toDate", ["in"] = "query", ["required"] = required, ["schema"] = new JsonObject { ["type"] = "string" } };

    private static JsonObject Fields(JsonObject json, string schema) => MadeUp.Schema(json, schema)["properties"]!.AsObject();

    private static JsonArray Required(JsonObject json, string schema) => MadeUp.Schema(json, schema)["required"]!.AsArray();
}
