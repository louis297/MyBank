using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MyBank.Contract.Tests;

/// <summary>CH8 R29: the checks of the contract's files know a result that is a document of ISO 20022.</summary>
public sealed class DocumentResultTests
{
    private static readonly string File = ContractCopy.Description;

    [Test]
    public void The_real_files_pass_every_check() => FailureAssert.None(ContractChecks.Run(RepositoryRoot.Find()));

    [Test]
    public void A_copy_with_the_made_up_paper_gives_no_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        FailureAssert.None(copy.Check());
    }

    [Test]
    public void No_message_is_a_failure_that_names_the_operation() =>
        MediaFails(media => media.Remove("x-iso20022-message"), "x-iso20022-message");

    [Test]
    public void No_elements_are_a_failure_that_names_the_operation() =>
        MediaFails(media => media.Remove("x-iso20022-elements"), "x-iso20022-elements");

    [Test]
    public void An_empty_list_of_elements_is_a_failure_that_names_the_operation() =>
        MediaFails(media => media["x-iso20022-elements"] = new JsonArray(), "x-iso20022-elements");

    [Test]
    public void A_path_that_is_there_twice_is_a_failure_that_names_the_operation() =>
        MediaFails(media => media["x-iso20022-elements"]!.AsArray().Add("Stmt/Id"), "Stmt/Id", "twice");

    [TestCase("Stmt//Id")]
    [TestCase("Stmt/ Id")]
    [TestCase("/Stmt/Id")]
    [TestCase("Stmt/Id/")]
    [TestCase("")]
    public void A_path_that_is_no_row_of_tags_is_a_failure_that_names_the_operation(string path) =>
        MediaFails(media => media["x-iso20022-elements"]!.AsArray().Add(path), $"'{path}'");

    [Test]
    public void A_schema_beside_the_message_is_a_failure_that_names_the_operation() =>
        MediaFails(media => media["schema"] = new JsonObject { ["$ref"] = "#/components/schemas/Error" }, "schema");

    [Test]
    public void A_message_whose_schema_is_not_here_is_a_failure_that_names_the_operation() =>
        MediaFails(media => media["x-iso20022-message"] = "camt.999.001.01", "camt.999.001.01");

    [Test]
    public void A_document_beside_json_is_a_failure_that_names_the_operation()
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        copy.EditDescription(json => MadeUpPaper.Content(json)["application/json"] =
            new JsonObject { ["schema"] = new JsonObject { ["$ref"] = "#/components/schemas/Error" } });

        FailureAssert.Has(copy.Check(), File, MadeUpPaper.Place, "application/xml", "application/json");
    }

    [Test]
    public void A_200_with_text_plain_is_still_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        copy.EditDescription(json =>
        {
            var content = MadeUpPaper.Content(json);
            content.Remove("application/xml");
            content["text/plain"] = new JsonObject();
        });

        FailureAssert.Has(copy.Check(), File, MadeUpPaper.Place, "text/plain");
    }

    [Test]
    public void A_request_body_that_is_a_document_is_still_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes().WithMadeUpPaper();
        copy.EditDescription(json => MadeUp.Post(json)["requestBody"]!["content"] =
            new JsonObject { ["application/xml"] = MadeUpPaper.Media(json).DeepClone() });

        FailureAssert.Has(copy.Check(), File, MadeUp.PostPlace, "the request body", "application/xml");
    }

    [Test]
    public void A_document_as_the_example_of_a_result_in_json_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.Write($"{ContractCopy.Examples}/getThings/oneThing.response.xml", MadeUpPaper.Paper);

        FailureAssert.Has(copy.Check(), $"{ContractCopy.Examples}/getThings/oneThing.response.xml", MadeUp.GetPlace, "JSON");
    }

    [Test]
    public void Json_as_the_example_of_a_result_that_is_a_document_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        copy.Write($"{MadeUpPaper.Folder}/onePaper.response.json", MadeUp.GetResponse);

        FailureAssert.Has(copy.Check(), $"{MadeUpPaper.Folder}/onePaper.response.json", MadeUpPaper.Place, "document");
    }

    [Test]
    public void An_example_that_is_not_well_formed_is_a_failure() =>
        PaperFails(paper => paper.Replace("</Stmt>", string.Empty, StringComparison.Ordinal), "Stmt");

    [Test]
    public void An_example_that_is_not_valid_under_the_schema_is_a_failure() =>
        PaperFails(paper => paper.Replace("10.50", "-10.50", StringComparison.Ordinal), "Amt", "-10.50");

    [Test]
    public void An_example_with_an_element_that_the_list_lacks_is_a_failure() =>
        PaperFails(paper => paper.Replace("<Acct>", "<ElctrncSeqNb>1</ElctrncSeqNb><Acct>", StringComparison.Ordinal), "Stmt/ElctrncSeqNb");

    /// <summary>The form of CH8 R3, which no schema says.</summary>
    [TestCase("<GrpHdr>", "<!-- a note --><GrpHdr>", "comment")]
    [TestCase("<GrpHdr>", "<?note a note?><GrpHdr>", "processing instruction")]
    [TestCase("<Document ", "<!DOCTYPE Document>\n<Document ", "DTD")]
    [TestCase("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n", "", "declaration")]
    [TestCase("encoding=\"UTF-8\"", "encoding=\"ISO-8859-1\"", "UTF-8")]
    [TestCase("<Document ", "<Document xmlns:x=\"urn:x\" ", "xmlns:x")]
    public void An_example_that_is_not_in_the_form_of_a_document_is_a_failure(string old, string replacement, string word) =>
        PaperFails(paper => paper.Replace(old, replacement, StringComparison.Ordinal), word);

    [Test]
    public void An_example_with_a_prefix_is_a_failure() =>
        PaperFails(
            paper => Regex.Replace(paper.Replace("xmlns=", "xmlns:c=", StringComparison.Ordinal), "<(/?)([A-Z])", "<$1c:$2"),
            "prefix");

    [Test]
    public void An_example_with_a_byte_order_mark_is_a_failure() => PaperFails(paper => "\uFEFF" + paper, "byte order mark");

    [Test]
    public void An_example_that_is_not_utf_8_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        var bytes = System.Text.Encoding.Latin1.GetBytes(MadeUpPaper.Paper.Replace("P-1", "P-é", StringComparison.Ordinal));
        System.IO.File.WriteAllBytes(copy.FullPath(MadeUpPaper.Example), bytes);

        FailureAssert.Has(copy.Check(), MadeUpPaper.Example, "UTF-8");
    }

    [Test]
    public void A_path_that_no_example_has_is_a_failure_that_names_the_path()
    {
        using var copy = ContractCopy.Make();
        copy.Delete($"{ContractCopy.Examples}/getStatement/dayWithPayments.response.xml");

        FailureAssert.Has(copy.Check(), $"{ContractCopy.Examples}/getStatement", "Stmt/Ntry/RvslInd");
    }

    [Test]
    public void No_example_of_a_document_is_a_failure()
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        copy.Delete(MadeUpPaper.Folder);

        FailureAssert.Has(copy.Check(), MadeUpPaper.Folder, "response example");
    }

    [Test]
    public void Two_things_wrong_at_once_give_two_failures()
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        copy.Raise();
        copy.EditDescription(json => MadeUpPaper.Media(json)["schema"] = new JsonObject { ["$ref"] = "#/components/schemas/Error" });
        copy.Write(
            MadeUpPaper.Example,
            MadeUpPaper.Paper.Replace("<Acct>", "<ElctrncSeqNb>1</ElctrncSeqNb><Acct>", StringComparison.Ordinal));

        var failures = copy.Check();

        Assert.That(failures, Has.Count.EqualTo(2), string.Join("\n", failures));
    }

    private static void MediaFails(Action<JsonObject> edit, params string[] words)
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        copy.EditDescription(json => edit(MadeUpPaper.Media(json)));

        FailureAssert.Has(copy.Check(), File, [MadeUpPaper.Place, .. words]);
    }

    private static void PaperFails(Func<string, string> edit, params string[] words)
    {
        using var copy = ContractCopy.Make().WithMadeUpPaper();
        var paper = edit(MadeUpPaper.Paper);
        Assert.That(paper, Is.Not.EqualTo(MadeUpPaper.Paper), "The test changed nothing.");
        copy.Write(MadeUpPaper.Example, paper);

        FailureAssert.Has(copy.Check(), MadeUpPaper.Example, words);
    }
}
