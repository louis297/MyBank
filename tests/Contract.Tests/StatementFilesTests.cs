using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Schema;

namespace MyBank.Contract.Tests;

/// <summary>CH8, Test list, R1, R7 and R8: what the contract's files say of an end-of-day statement, with no bank.</summary>
public sealed class StatementFilesTests
{
    private const string Message = "camt.053.001.08";
    private const string Details = "Stmt/Ntry/NtryDtls/TxDtls";

    /// <summary>The table "The elements of a statement" of the spec, in its order.</summary>
    private static readonly string[] Elements =
    [
        "GrpHdr/MsgId",
        "GrpHdr/CreDtTm",
        "Stmt/Id",
        "Stmt/Acct/Id/Othr/Id",
        "Stmt/Acct/Ccy",
        "Stmt/Bal/Tp/CdOrPrtry/Cd",
        "Stmt/Bal/Amt",
        "Stmt/Bal/CdtDbtInd",
        "Stmt/Bal/Dt/Dt",
        "Stmt/Ntry/Amt",
        "Stmt/Ntry/CdtDbtInd",
        "Stmt/Ntry/RvslInd",
        "Stmt/Ntry/Sts/Cd",
        "Stmt/Ntry/BookgDt/Dt",
        "Stmt/Ntry/ValDt/Dt",
        "Stmt/Ntry/AcctSvcrRef",
        "Stmt/Ntry/BkTxCd/Prtry/Cd",
        $"{Details}/Refs/EndToEndId",
        $"{Details}/Refs/Prtry/Tp",
        $"{Details}/Refs/Prtry/Ref",
        $"{Details}/RltdPties/Dbtr/Pty/Nm",
        $"{Details}/RltdPties/DbtrAcct/Id/Othr/Id",
        $"{Details}/RltdPties/Cdtr/Pty/Nm",
        $"{Details}/RltdPties/CdtrAcct/Id/Othr/Id",
        $"{Details}/RmtInf/Ustrd",
        $"{Details}/RtrInf/Rsn/Cd",
    ];

    private static readonly string Root = RepositoryRoot.Find();

    [Test]
    public void The_description_has_the_operation_get_statement_whose_result_is_a_camt_053_document()
    {
        var operation = GetStatement();

        Assert.That((operation.Place, operation.ResultIsDocument, operation.ResultMessage), Is.EqualTo(("GET /v1/accounts/{accountNumber}/statements/{statementDate}", true, Message)));
        Assert.That(operation.Json["responses"]!["200"]!["content"]!.AsObject().Select(content => content.Key), Is.EqualTo(new[] { "application/xml" }));
    }

    [Test]
    public void The_element_list_is_that_of_the_spec_and_each_path_ends_at_a_value_of_the_messages_schema()
    {
        Assert.That(GetStatement().ResultElements, Is.EqualTo(Elements));
        Assert.That(Elements, Has.Length.EqualTo(26));

        var root = (XmlSchemaElement)IsosSchema().GlobalElements[new XmlQualifiedName("Document", $"urn:iso:std:iso:20022:tech:xsd:{Message}")]!;
        foreach (var path in Elements)
        {
            var at = root;
            foreach (var tag in path.Split('/').Prepend("BkToCstmrStmt"))
            {
                at = Children(at).SingleOrDefault(child => child.QualifiedName.Name == tag)!;
                Assert.That(at, Is.Not.Null, $"{path}: the schema has no {tag} there");
            }

            Assert.That(Children(at), Is.Empty, $"{path}: a value, and no element that contains others");
        }
    }

    [Test]
    public void Every_example_of_a_statement_is_a_document_in_the_form_of_the_description()
    {
        var examples = Directory.GetFiles(Path.Combine(Root, ContractPaths.Examples(1), "getStatement"));

        Assert.That(examples, Is.Not.Empty);
        foreach (var example in examples)
        {
            Assert.That(DocumentForm.Faults(GetStatement(), File.ReadAllBytes(example)), Is.Empty, Path.GetFileName(example));
        }
    }

    [TestCase("unknownStatement", 404)]
    [TestCase("statementNotReady", 503)]
    public void Each_error_kind_of_a_statement_has_its_status_and_its_example(string kind, int status)
    {
        var description = Read();

        Assert.That(ErrorKinds.Of(description).Single(one => one.Kind == kind).Statuses, Is.EqualTo(new[] { status }));
        Assert.That(ErrorKinds.Listed(description), Does.Contain(kind));
        var example = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, ContractPaths.Examples(1), "errors", $"{kind}.json")))!;
        Assert.That(((string?)example["kind"], (int?)example["status"]), Is.EqualTo((kind, status)));
    }

    /// <summary>R8: the prose names every error that a request for a statement may get.</summary>
    [Test]
    public void The_description_has_a_section_on_end_of_day_statements_that_says_when_there_is_one()
    {
        var section = Introduction.Section("End-of-day statements");

        foreach (var kind in new[] { "statementNotReady", "feedStopped", "unknownStatement", "unknownAccount", "invalidRequest" })
        {
            Assert.That(section, Does.Contain($"- `{kind}`: "));
        }
    }

    private static Operation GetStatement() => Operation.All(Read()).Single(operation => operation.OperationId == "getStatement");

    private static JsonObject Read() => Description.Read(Root, ContractPaths.Description(1)).Json!;

    /// <summary>The file of ISO's schema, read by the test itself: it looks for paths, and not at a document.</summary>
    private static XmlSchemaSet IsosSchema()
    {
        var schemas = new XmlSchemaSet { XmlResolver = null };
        using var reader = XmlReader.Create(
            Path.Combine(Root, "tests", "Testing", "Iso20022", $"{Message}.xsd"),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        schemas.Add(targetNamespace: null, reader);
        schemas.Compile();
        return schemas;
    }

    /// <summary>The elements that the schema allows inside an element, those of each choice among them.</summary>
    private static IEnumerable<XmlSchemaElement> Children(XmlSchemaElement element) =>
        element.ElementSchemaType is XmlSchemaComplexType { ContentTypeParticle: XmlSchemaGroupBase group } ? Within(group) : [];

    private static IEnumerable<XmlSchemaElement> Within(XmlSchemaGroupBase group) => group.Items.Cast<XmlSchemaObject>().SelectMany(item => item switch
    {
        XmlSchemaElement element => [element],
        XmlSchemaGroupBase inner => Within(inner),
        _ => [],
    });
}
