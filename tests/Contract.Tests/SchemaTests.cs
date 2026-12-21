using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R7 and R8: how a schema and a field are written. Each case changes one thing in the made-up schemas.</summary>
public sealed class SchemaTests
{
    private static readonly string File = ContractCopy.Description;

    [Test]
    public void A_keyword_one_of_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Schema(json, "Thing")["oneOf"] = new JsonArray(new JsonObject { ["required"] = new JsonArray("kind") }));

        FailureAssert.Has(failures, File, "Thing", "oneOf");
    }

    [Test]
    public void A_keyword_format_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "kind")["format"] = "word");

        FailureAssert.Has(failures, File, "Thing", "format");
    }

    [Test]
    public void A_type_number_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Schema(json, "Thing")["properties"]!["weight"] = Field(new JsonObject { ["type"] = "number" }));

        FailureAssert.Has(failures, File, "Thing", "number");
    }

    [Test]
    public void A_type_that_is_a_list_with_null_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "kind")["type"] = new JsonArray("string", "null"));

        FailureAssert.Has(failures, File, "Thing", "kind", "type");
    }

    [Test]
    public void A_required_field_that_the_object_does_not_have_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Schema(json, "Thing")["required"]!.AsArray().Add("colour"));

        FailureAssert.Has(failures, File, "Thing", "colour");
    }

    [Test]
    public void A_string_field_with_no_greatest_length_enum_or_const_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "kind").Remove("enum"));

        FailureAssert.Has(failures, File, "Thing", "kind", "maxLength");
    }

    [Test]
    public void A_field_that_refers_to_text_and_gives_no_greatest_length_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "name").Remove("maxLength"));

        FailureAssert.Has(failures, File, "Thing", "name", "maxLength");
    }

    [Test]
    public void A_field_with_both_enum_and_extensible_enum_is_a_failure_that_names_the_schema()
    {
        var failures = Check(json => MadeUp.Field(json, "ThingAnswer", "status")["enum"] = new JsonArray("accepted", "rejected"));

        FailureAssert.Has(failures, File, "ThingAnswer", "status", "x-extensible-enum");
    }

    [Test]
    public void An_object_that_a_request_body_reaches_without_additional_properties_false_is_a_failure()
    {
        var failures = Check(json => MadeUp.Schema(json, "ThingInstruction").Remove("additionalProperties"));

        FailureAssert.Has(failures, File, "ThingInstruction", "additionalProperties");
    }

    [Test]
    public void An_object_that_a_request_body_reaches_through_two_refs_without_additional_properties_false_is_a_failure()
    {
        var failures = Check(json => MadeUp.Schema(json, "ThingNote").Remove("additionalProperties"));

        FailureAssert.Has(failures, File, "ThingNote", "additionalProperties");
    }

    [Test]
    public void The_schema_of_a_200_body_with_additional_properties_is_a_failure()
    {
        var failures = Check(json => MadeUp.Schema(json, "Things")["additionalProperties"] = false);

        FailureAssert.Has(failures, File, "Things", "additionalProperties");
    }

    [Test]
    public void The_schema_error_with_additional_properties_is_a_failure()
    {
        var failures = Check(json => MadeUp.Schema(json, "Error")["additionalProperties"] = false);

        FailureAssert.Has(failures, File, "Error", "additionalProperties");
    }

    [Test]
    public void A_field_name_in_snake_case_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => Rename(MadeUp.Schema(json, "Thing"), "valueDate", "value_date"));

        FailureAssert.Has(failures, File, "value_date", "lowerCamelCase");
    }

    [Test]
    public void A_field_with_no_description_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "kind").Remove("description"));

        FailureAssert.Has(failures, File, "kind", "description");
    }

    [Test]
    public void A_field_with_no_origin_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "kind").Remove("x-origin"));

        FailureAssert.Has(failures, File, "kind", "x-origin");
    }

    [Test]
    public void An_origin_that_is_not_one_of_the_three_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "valueDate")["x-origin"] = "iso");

        FailureAssert.Has(failures, File, "valueDate", "iso");
    }

    [Test]
    public void An_origin_iso20022_with_no_elements_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "valueDate").Remove("x-iso20022"));

        FailureAssert.Has(failures, File, "valueDate", "x-iso20022");
    }

    [Test]
    public void An_entry_with_no_element_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "valueDate")["x-iso20022"]![0]!.AsObject().Remove("element"));

        FailureAssert.Has(failures, File, "valueDate", "element");
    }

    [Test]
    public void An_origin_bank_with_elements_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "kind")["x-iso20022"] = new JsonArray(new JsonObject { ["element"] = "Kind" }));

        FailureAssert.Has(failures, File, "kind", "x-iso20022");
    }

    [Test]
    public void A_field_value_date_that_refers_to_instant_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => MadeUp.Field(json, "Thing", "valueDate")["$ref"] = "#/components/schemas/Instant");

        FailureAssert.Has(failures, File, "valueDate", "Instant");
    }

    [Test]
    public void A_field_value_that_refers_to_business_date_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => Rename(MadeUp.Schema(json, "Thing"), "valueDate", "value"));

        FailureAssert.Has(failures, File, "/value", "BusinessDate");
    }

    [Test]
    public void A_field_created_date_time_that_refers_to_business_date_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => Rename(MadeUp.Schema(json, "Thing"), "valueDate", "createdDateTime"));

        FailureAssert.Has(failures, File, "createdDateTime", "BusinessDate");
    }

    [Test]
    public void A_field_account_that_refers_to_account_number_is_a_failure_that_names_the_field()
    {
        var failures = Check(json => Rename(MadeUp.Schema(json, "Things"), "accountNumber", "account"));

        FailureAssert.Has(failures, File, "account", "AccountNumber");
    }

    private static IReadOnlyList<ContractFailure> Check(Action<JsonObject> edit)
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.EditDescription(edit);
        return copy.Check();
    }

    private static JsonObject Field(JsonObject schema)
    {
        schema["description"] = "A field.";
        schema["x-origin"] = "bank";
        return schema;
    }

    /// <summary>Renames a field, in properties and in required.</summary>
    private static void Rename(JsonObject schema, string from, string to)
    {
        var properties = schema["properties"]!.AsObject();
        var field = properties[from]!;
        properties.Remove(from);
        properties[to] = field;
        if (schema["required"] is JsonArray required)
        {
            for (var index = 0; index < required.Count; index++)
            {
                if ((string?)required[index] == from)
                {
                    required[index] = to;
                }
            }
        }
    }
}
