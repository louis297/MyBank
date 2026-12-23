using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R5 and R6: the description is one valid OpenAPI document, and how a route is written.</summary>
public sealed class DocumentTests
{
    private static readonly string File = ContractCopy.Description;

    [Test]
    public void A_copy_with_the_made_up_routes_gives_no_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        FailureAssert.None(copy.Check());
    }

    [Test]
    public void A_copy_written_back_as_json_gives_no_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(_ => { });
        FailureAssert.None(copy.Check());
    }

    [Test]
    public void Openapi_3_0_3_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(File, "openapi: 3.1.1", "openapi: 3.0.3");

        FailureAssert.Has(copy.Check(), File, "openapi", "3.0.3");
    }

    [Test]
    public void A_type_that_the_reader_does_not_know_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json => MadeUp.Schema(json, "Id")["type"] = "text");

        FailureAssert.Has(copy.Check(), File, "Id", "text");
    }

    [Test]
    public void A_ref_to_a_schema_that_is_not_there_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(File, "$ref: '#/components/schemas/Error'", "$ref: '#/components/schemas/Nothing'");

        FailureAssert.Has(copy.Check(), File, "warning");
    }

    [Test]
    public void A_ref_to_another_file_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(File, "$ref: '#/components/schemas/Error'", "$ref: 'other.yaml#/Thing'");

        FailureAssert.Has(copy.Check(), File, "other.yaml#/Thing");
    }

    [Test]
    public void A_servers_list_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json => json["servers"] = new JsonArray(new JsonObject { ["url"] = "https://bank.example" }));

        FailureAssert.Has(copy.Check(), File, "servers");
    }

    [Test]
    public void A_webhooks_map_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => json["webhooks"] = new JsonObject { ["thing"] = new JsonObject { ["post"] = MadeUp.Post(json).DeepClone() } });

        FailureAssert.Has(copy.Check(), File, "webhooks");
    }

    [TestCase("/accounts")]
    [TestCase("/v2/accounts")]
    public void A_path_outside_v1_is_a_failure(string path)
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json =>
        {
            var paths = json["paths"]!.AsObject();
            var item = paths[MadeUp.Path]!;
            paths.Remove(MadeUp.Path);
            paths[path] = item;
        });

        FailureAssert.Has(copy.Check(), File, path);
    }

    [Test]
    public void A_method_put_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json =>
        {
            var item = json["paths"]![MadeUp.Path]!.AsObject();
            var get = item["get"]!;
            item.Remove("get");
            item["put"] = get;
        });

        FailureAssert.Has(copy.Check(), File, "PUT " + MadeUp.Path);
    }

    [Test]
    public void No_operation_id_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json).Remove("operationId"));

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "operationId");
    }

    [Test]
    public void The_operation_id_of_another_operation_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Post(json)["operationId"] = "getThings");

        FailureAssert.Has(copy.Check(), File, MadeUp.PostPlace, "getThings");
    }

    [Test]
    public void An_operation_id_that_is_not_lower_camel_case_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["operationId"] = "GetThings");

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "GetThings");
    }

    [Test]
    public void No_description_of_an_operation_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json).Remove("description"));

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "description");
    }

    [Test]
    public void A_response_204_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["responses"]!["204"] = new JsonObject { ["description"] = "Nothing." });

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "204");
    }

    [Test]
    public void No_default_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["responses"]!.AsObject().Remove("default"));

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "default");
    }

    [Test]
    public void A_default_that_is_not_the_ref_to_the_error_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["responses"]!["default"] = new JsonObject { ["description"] = "Something went wrong." });

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "default");
    }

    [Test]
    public void A_200_with_text_plain_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json =>
        {
            var content = MadeUp.Get(json)["responses"]!["200"]!["content"]!.AsObject();
            var media = content["application/json"]!;
            content.Remove("application/json");
            content["text/plain"] = media;
        });

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "text/plain");
    }

    [Test]
    public void A_200_whose_schema_is_written_in_place_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json =>
            MadeUp.Get(json)["responses"]!["200"]!["content"]!["application/json"]!["schema"] = MadeUp.Schema(json, "Things").DeepClone());

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "$ref");
    }

    [Test]
    public void A_200_without_the_version_header_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["responses"]!["200"]!["headers"]!.AsObject().Remove("MyBank-Contract-Version"));

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "MyBank-Contract-Version");
    }

    [Test]
    public void A_body_that_is_not_required_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Post(json)["requestBody"]!["required"] = false);

        FailureAssert.Has(copy.Check(), File, MadeUp.PostPlace, "required");
    }

    [TestCase("/v1/Things", "Things")]
    [TestCase("/v1/my_things", "my_things")]
    public void A_literal_segment_that_is_not_lower_case_with_hyphens_is_a_failure_that_names_the_operation(string path, string segment)
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json =>
        {
            var paths = json["paths"]!.AsObject();
            var item = paths[MadeUp.Path]!.AsObject();
            item.Remove("post");
            var get = item["get"]!.AsObject();
            get["parameters"] = new JsonArray();
            paths.Remove(MadeUp.Path);
            paths[path] = item;
        });

        FailureAssert.Has(copy.Check(), File, "GET " + path, segment);
    }

    [Test]
    public void A_parameter_in_a_header_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["parameters"]![1]!["in"] = "header");

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "header");
    }

    [Test]
    public void A_parameter_named_in_snake_case_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["parameters"]![1]!["name"] = "account_number");

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "account_number");
    }

    [Test]
    public void A_parameter_with_no_description_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["parameters"]![1]!.AsObject().Remove("description"));

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "fromDate", "description");
    }

    [Test]
    public void A_security_on_the_operation_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(json => MadeUp.Get(json)["security"] = new JsonArray(new JsonObject { ["credential"] = new JsonArray() }));

        FailureAssert.Has(copy.Check(), File, MadeUp.GetPlace, "security");
    }
}
