using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG2, "Test list": a canned handler that answers the reads of R12 from one of two sets of canned responses,
/// <b>the image</b> or <b>the loaded bank</b>, which a test may change one answer of. It answers every write as
/// Fineract 1.16.1 did, with a new <c>resourceId</c> for each create, unless the test makes that write fail.
/// It keeps no state: a write changes no answer.
/// </summary>
public sealed class FakeFineract
{
    public const string ApiPath = "/fineract-provider/api/v1";

    /// <summary>The reads of R12, in their order, before the products' own.</summary>
    public static readonly string[] Reads =
    [
        "/configurations", "/workingdays", "/offices", "/holidays?officeId=1", "/currencies",
        "/glaccounts", "/taxes/component", "/taxes/group", "/savingsproducts",
    ];

    /// <summary>The two reads of the code <c>Customer Identifier</c> (MG6 R6), after the products' own.</summary>
    public static readonly string[] CodeReads = ["/codes/name/Customer%20Identifier", "/codes/name/Customer%20Identifier/codevalues"];

    private static readonly Dictionary<string, string> Files = new()
    {
        ["/configurations"] = "configurations",
        ["/workingdays"] = "workingdays",
        ["/offices"] = "offices",
        ["/holidays?officeId=1"] = "holidays",
        ["/currencies"] = "currencies",
        ["/glaccounts"] = "glaccounts",
        ["/taxes/component"] = "taxes-component",
        ["/taxes/group"] = "taxes-group",
        ["/savingsproducts"] = "savingsproducts",
        ["/codes/name/Customer%20Identifier"] = "identifier-code",
        ["/codes/name/Customer%20Identifier/codevalues"] = "identifier-types",
    };

    private readonly CannedHandler _handler;

    private FakeFineract(CannedHandler handler, string set)
    {
        _handler = handler;
        foreach (var (path, file) in Files)
        {
            Answers[path] = JsonNode.Parse(Canned.Body(Path.Combine(set, file)));
        }

        if (set == "loaded")
        {
            for (var id = 1; id <= 4; id++)
            {
                Answers[$"/savingsproducts/{id}"] = JsonNode.Parse(Canned.Body(Path.Combine(set, $"savingsproduct-{id}")));
            }
        }

        handler.Respond = (sent, _) => Task.FromResult(Answer(sent));
    }

    /// <summary>What an empty Fineract answers to the reads of R12.</summary>
    public static FakeFineract Image(CannedHandler handler) => new(handler, "image");

    /// <summary>What Fineract answers when every piece is as ruled.</summary>
    public static FakeFineract Loaded(CannedHandler handler) => new(handler, "loaded");

    /// <summary>The body of the answer to each GET, by path and query below the base address.</summary>
    public Dictionary<string, JsonNode?> Answers { get; } = [];

    /// <summary>The <c>resourceId</c> the next create is answered with.</summary>
    public int NextResourceId { get; set; } = 101;

    /// <summary>
    /// Gives a write a response of the test's, by the request and the number of the write (from 1), or null for
    /// Fineract's own answer. A response that throws <see cref="HttpRequestException"/> is no response at all.
    /// </summary>
    public Func<SentRequest, int, HttpResponseMessage?> Write { get; set; } = (_, _) => null;

    /// <summary>The requests sent, as method and path and query below the base address.</summary>
    public IReadOnlyList<string> Requests => [.. _handler.Sent.Select(sent => $"{sent.Method} {Below(sent)}")];

    /// <summary>The requests sent that are not a GET.</summary>
    public IReadOnlyList<SentRequest> Writes => [.. _handler.Sent.Where(sent => sent.Method != "GET")];

    /// <summary>The path and query of a request below the base address.</summary>
    public static string Below(SentRequest sent) => sent.PathAndQuery[ApiPath.Length..];

    // What a test changes.
    public JsonArray GlAccounts => Answers["/glaccounts"]!.AsArray();

    public JsonObject GlAccount(string code) => (JsonObject)GlAccounts.Single(account => (string?)account!["glCode"] == code)!;

    public JsonArray TaxComponents => Answers["/taxes/component"]!.AsArray();

    public JsonObject TaxComponent(string name) => (JsonObject)TaxComponents.Single(component => (string?)component!["name"] == name)!;

    public JsonArray TaxGroups => Answers["/taxes/group"]!.AsArray();

    public JsonObject TaxGroup(string name) => (JsonObject)TaxGroups.Single(group => (string?)group!["name"] == name)!;

    public JsonArray ProductList => Answers["/savingsproducts"]!.AsArray();

    /// <summary>A product as <c>GET /savingsproducts/{id}</c> gives it, by its short name.</summary>
    public JsonObject Product(string shortName)
    {
        var id = (int)ProductList.Single(product => (string?)product!["shortName"] == shortName)!["id"]!;
        return (JsonObject)Answers[$"/savingsproducts/{id}"]!;
    }

    /// <summary>The values of the code <c>Customer Identifier</c>.</summary>
    public JsonArray IdentifierTypes => Answers["/codes/name/Customer%20Identifier/codevalues"]!.AsArray();

    public JsonObject IdentifierType(string name) => (JsonObject)IdentifierTypes.Single(type => (string?)type!["name"] == name)!;

    public JsonArray Settings => Answers["/configurations"]!["globalConfiguration"]!.AsArray();

    public JsonObject Setting(string name) => (JsonObject)Settings.Single(setting => (string?)setting!["name"] == name)!;

    public JsonArray SelectedCurrencies => Answers["/currencies"]!["selectedCurrencyOptions"]!.AsArray();

    /// <summary>A copy of a node, to add to a list beside the original.</summary>
    public static JsonNode Copy(JsonNode node) => JsonNode.Parse(node.ToJsonString())!;

    private int _writes;

    private HttpResponseMessage Answer(SentRequest sent)
    {
        var path = Below(sent);
        if (sent.Method == "GET")
        {
            if (Answers.TryGetValue(path, out var body))
            {
                return Json(200, body!.ToJsonString());
            }

            return path.StartsWith("/savingsproducts/", StringComparison.Ordinal)
                ? CannedHandler.CannedResponse(404, "resource-not-found")
                : CannedHandler.CannedResponse(404, "other-shape-404");
        }

        _writes++;
        if (Write(sent, _writes) is { } chosen)
        {
            return chosen;
        }

        return (sent.Method, path) switch
        {
            ("PUT", "/configurations/name/enable-business-date") =>
                Json(200, """{"resourceId":44,"changes":{"enabled":true}}"""),
            ("PUT", "/currencies") =>
                Json(200, """{"currencies":["NZD","USD"],"changes":{"currencies":["NZD","USD"]}}"""),
            ("POST", "/codes/1/codevalues") => Json(200, """{"resourceId":1,"subResourceId":23}"""),
            ("POST", _) => Json(200, $$"""{"resourceId":{{NextResourceId++}}}"""),
            _ => CannedHandler.CannedResponse(404, "other-shape-404"),
        };
    }

    public static HttpResponseMessage Json(int status, string body) =>
        CannedHandler.Response(status, System.Text.Encoding.UTF8.GetBytes(body));

    /// <summary>A refusal in Fineract's shape, with one error code.</summary>
    public static HttpResponseMessage Refusal(int status, string code) => Json(status, new JsonObject
    {
        ["developerMessage"] = "Made up for a test.",
        ["httpStatusCode"] = status.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["defaultUserMessage"] = "Made up for a test.",
        ["userMessageGlobalisationCode"] = code,
        ["errors"] = new JsonArray(),
    }.ToJsonString());

    /// <summary>No response: the connection fails.</summary>
    public static HttpResponseMessage NoResponse() => throw new HttpRequestException("The test's connection failed.");
}
