using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R9 to R11: the error kinds, the examples, and the names that do not occur.</summary>
public sealed class ErrorKindAndExampleTests
{
    private static readonly string File = ContractCopy.Description;
    private static readonly string Errors = $"{ContractCopy.Examples}/errors";

    /// <summary>The kinds of version 0.1.0, each with its statuses.</summary>
    private static readonly string[] FirstKinds =
    [
        "invalidRequest 400,413,415",
        "unknownCursor 400",
        "unauthenticated 401",
        "unknownAccount 404",
        "unknownRoute 404,405",
        "instructionIdReused 409",
        "internalError 500",
        "feedStopped 503",
        "unavailable 503",
    ];

    [Test]
    public void The_real_description_has_the_nine_kinds_of_the_first_version_with_their_statuses_in_order() =>
        Assert.That(FirstKindsOf(Real()), Is.EqualTo(FirstKinds));

    /// <summary>A later contract change may add a kind anywhere, and leaves the test above standing (CH8 R29).</summary>
    [Test]
    public void The_nine_kinds_are_found_among_others()
    {
        var json = Real();
        var kinds = json["x-error-kinds"]!.AsObject();
        kinds.Insert(kinds.IndexOf("unknownRoute") + 1, "somethingElse", new JsonArray(404));
        kinds.Add("yetAnother", new JsonArray(503));

        Assert.That(FirstKindsOf(json), Is.EqualTo(FirstKinds));
    }

    [Test]
    public void The_nine_kinds_are_not_found_in_another_order_or_with_another_status()
    {
        var exchanged = Real();
        var kinds = exchanged["x-error-kinds"]!.AsObject();
        var first = kinds["invalidRequest"]!;
        kinds.Remove("invalidRequest");
        kinds.Insert(kinds.IndexOf("unknownCursor") + 1, "invalidRequest", first);
        var narrowed = Real();
        narrowed["x-error-kinds"]!["unknownRoute"] = new JsonArray(404);

        Assert.That(FirstKindsOf(exchanged), Is.Not.EqualTo(FirstKinds));
        Assert.That(FirstKindsOf(narrowed), Is.Not.EqualTo(FirstKinds));
    }

    [Test]
    public void A_kind_in_x_error_kinds_that_the_field_kind_lacks_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json => json["x-error-kinds"]!["somethingElse"] = new JsonArray(400));

        FailureAssert.Has(copy.Check(), File, "somethingElse", "x-extensible-enum");
    }

    [Test]
    public void A_kind_of_the_field_kind_that_x_error_kinds_lacks_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json => KindValues(json).Add("somethingElse"));

        FailureAssert.Has(copy.Check(), File, "somethingElse", "x-error-kinds");
    }

    [Test]
    public void The_same_kinds_in_another_order_are_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json =>
        {
            var kinds = json["x-error-kinds"]!.AsObject();
            var first = kinds["invalidRequest"]!;
            kinds.Remove("invalidRequest");
            kinds["invalidRequest"] = first;
        });

        FailureAssert.Has(copy.Check(), File, "order");
    }

    [Test]
    public void A_status_200_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json => json["x-error-kinds"]!["unknownRoute"]!.AsArray().Add(200));

        FailureAssert.Has(copy.Check(), File, "unknownRoute", "200");
    }

    [Test]
    public void A_kind_with_no_status_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json => json["x-error-kinds"]!["unknownCursor"] = new JsonArray());

        FailureAssert.Has(copy.Check(), File, "unknownCursor", "no status");
    }

    [Test]
    public void A_missing_example_of_a_kind_and_status_is_a_failure_that_names_the_file()
    {
        using var copy = ContractCopy.Make();
        copy.Delete($"{Errors}/unknownRoute.405.json");

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.405.json", "missing");
    }

    [Test]
    public void An_example_of_a_status_the_kind_does_not_have_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write($"{Errors}/unknownRoute.500.json", ErrorBody(500, "unknownRoute"));

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.500.json", "500");
    }

    [Test]
    public void An_example_of_a_kind_the_description_does_not_have_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write($"{Errors}/somethingElse.json", ErrorBody(400, "somethingElse"));

        FailureAssert.Has(copy.Check(), $"{Errors}/somethingElse.json", "somethingElse");
    }

    [Test]
    public void An_error_example_whose_kind_is_not_its_files_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write($"{Errors}/unknownRoute.json", ErrorBody(404, "unknownAccount"));

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.json", "kind", "unknownAccount");
    }

    [Test]
    public void An_error_example_whose_status_is_not_its_files_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write($"{Errors}/unknownRoute.json", ErrorBody(405, "unknownRoute"));

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.json", "status", "405");
    }

    [Test]
    public void An_error_example_with_a_member_type_is_a_failure_in_the_closed_reading()
    {
        using var copy = ContractCopy.Make();
        copy.Write($"{Errors}/unknownRoute.json", ErrorBody(404, "unknownRoute", "\"type\": \"about:blank\", "));

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.json", "type");
    }

    [Test]
    public void An_error_example_with_no_trace_id_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write($"{Errors}/unknownRoute.json", """{ "status": 404, "kind": "unknownRoute", "title": "No such route in the contract." }""");

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.json", "traceId");
    }

    [Test]
    public void An_example_that_is_not_utf_8_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        System.IO.File.WriteAllBytes(copy.FullPath($"{Errors}/unknownRoute.json"), [0x7B, 0xFF, 0x7D]);

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.json", "UTF-8");
    }

    [Test]
    public void An_example_that_is_not_an_object_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write($"{Errors}/unknownRoute.json", "[]");

        FailureAssert.Has(copy.Check(), $"{Errors}/unknownRoute.json", "object");
    }

    [Test]
    public void An_operation_with_no_folder_of_examples_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Delete($"{ContractCopy.Examples}/getThings");

        FailureAssert.Has(copy.Check(), $"{ContractCopy.Examples}/getThings", "response example");
    }

    [Test]
    public void A_folder_with_only_a_request_example_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Delete(MadeUp.GetResponseExample);
        copy.Write($"{ContractCopy.Examples}/getThings/oneThing.request.json", MadeUp.PostRequest);

        var failures = copy.Check();

        FailureAssert.Has(failures, $"{ContractCopy.Examples}/getThings", "response example");
        FailureAssert.Has(failures, $"{ContractCopy.Examples}/getThings/oneThing.request.json", "no request body");
    }

    [Test]
    public void An_operation_with_a_body_and_no_request_example_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Delete(MadeUp.PostRequestExample);

        FailureAssert.Has(copy.Check(), $"{ContractCopy.Examples}/addThing", "request example");
    }

    [Test]
    public void A_response_example_that_lacks_a_required_field_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Write(MadeUp.GetResponseExample, """{ "things": [] }""");

        FailureAssert.Has(copy.Check(), MadeUp.GetResponseExample, "accountNumber");
    }

    [Test]
    public void A_request_example_with_a_field_the_schema_does_not_have_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Write(MadeUp.PostRequestExample, """{ "instructionId": "I-1", "amount": { "amount": "1.00", "currency": "NZD" }, "colour": "red" }""");

        FailureAssert.Has(copy.Check(), MadeUp.PostRequestExample, "colour");
    }

    [Test]
    public void A_case_that_is_not_lower_camel_case_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Write($"{ContractCopy.Examples}/getThings/Good.response.json", MadeUp.GetResponse);

        FailureAssert.Has(copy.Check(), $"{ContractCopy.Examples}/getThings/Good.response.json", "Good");
    }

    [Test]
    public void A_folder_for_an_operation_that_the_description_does_not_have_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Write($"{ContractCopy.Examples}/getOthers/oneOther.response.json", MadeUp.GetResponse);

        FailureAssert.Has(copy.Check(), $"{ContractCopy.Examples}/getOthers", "getOthers");
    }

    [Test]
    public void A_file_that_is_not_an_example_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Write($"{ContractCopy.Examples}/getThings/notes.md", "Notes.\n");

        FailureAssert.Has(copy.Check(), $"{ContractCopy.Examples}/getThings/notes.md");
    }

    [Test]
    public void The_word_fineract_in_the_description_is_a_failure_that_names_the_file_and_the_line()
    {
        using var copy = ContractCopy.Make();
        copy.SetDescribedVersion(copy.DescribedVersion + "\n  x-backend: fineract");
        var line = copy.Read(File).Split('\n').ToList().FindIndex(text => text.Contains("fineract", StringComparison.Ordinal)) + 1;

        FailureAssert.Has(copy.Check(), File, $"line {line}", "Fineract");
    }

    [Test]
    public void The_word_mywealth_in_the_changelog_is_a_failure_that_names_the_file_and_the_line()
    {
        using var copy = ContractCopy.Make();
        copy.Append(ContractCopy.Changelog, "Made for MyWealth.\n");
        var line = copy.Read(ContractCopy.Changelog).Split('\n').Length - 1;

        FailureAssert.Has(copy.Check(), ContractCopy.Changelog, $"line {line}", "MyWealth");
    }

    [Test]
    public void Two_things_wrong_at_once_give_two_failures()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Write($"{ContractCopy.Examples}/getThings/notes.md", "Notes.\n");
        copy.Append(ContractCopy.Changelog, "Made for MyWealth.\n");

        var failures = copy.Check();

        Assert.That(failures, Has.Count.EqualTo(2), string.Join("\n", failures));
    }

    private static JsonObject Real() => Description.Read(RepositoryRoot.Find(), ContractPaths.Description(1)).Json!;

    /// <summary>What the description has of the kinds of version 0.1.0, in its own order.</summary>
    private static IEnumerable<string> FirstKindsOf(JsonObject json) =>
        ErrorKinds.Of(json)
            .Where(kind => FirstKinds.Any(first => first.Split(' ')[0] == kind.Kind))
            .Select(kind => $"{kind.Kind} {string.Join(",", kind.Statuses)}");

    private static JsonArray KindValues(JsonObject json) =>
        json["components"]!["schemas"]!["Error"]!["properties"]!["kind"]!["x-extensible-enum"]!.AsArray();

    private static string ErrorBody(int status, string kind, string more = "") =>
        $$"""{ {{more}}"status": {{status}}, "kind": "{{kind}}", "title": "A title.", "traceId": "0af7651916cd43dd8448eb211c80319c" }""";
}
