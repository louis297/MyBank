using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH7, Test list, R1 to R5: what the contract's files say of a credential, with no bank.</summary>
public sealed class CredentialFilesTests
{
    private static readonly JsonObject Json = Description.Read(RepositoryRoot.Find(), ContractPaths.Description(1)).Json!;

    /// <summary>The operations that version 0.6.0 had: a credential added none.</summary>
    private static readonly string[] EarlierOperations = ["listEntries", "sendPaymentInstruction", "sendReturnInstruction"];

    [Test]
    public void The_description_has_the_one_security_scheme_credential_for_every_route()
    {
        var schemes = Json["components"]!["securitySchemes"]!.AsObject();

        Assert.That(schemes.Select(scheme => scheme.Key), Is.EqualTo(new[] { "credential" }));
        Assert.That(((string?)schemes["credential"]!["type"], (string?)schemes["credential"]!["scheme"]), Is.EqualTo(("http", "bearer")));
        Assert.That(Json["security"]!.AsArray().Select(security => security!.ToJsonString()), Is.EqualTo(new[] { """{"credential":[]}""" }));
    }

    [Test]
    public void The_three_operations_from_before_a_credential_are_there() =>
        Assert.That(EarlierOperationsOf(Json), Is.EquivalentTo(EarlierOperations));

    /// <summary>A later contract change may add an operation, and leaves the test above standing (CH8 R29).</summary>
    [Test]
    public void The_three_operations_are_found_beside_a_fourth_and_missed_when_one_is_gone()
    {
        var more = Json.DeepClone().AsObject();
        more["paths"]!["/v1/others"] = new JsonObject { ["get"] = new JsonObject { ["operationId"] = "getOthers" } };
        var fewer = Json.DeepClone().AsObject();
        fewer["paths"]!.AsObject().Remove("/v1/accounts/{accountNumber}/entries");

        Assert.That(EarlierOperationsOf(more), Is.EquivalentTo(EarlierOperations));
        Assert.That(EarlierOperationsOf(fewer), Is.Not.EquivalentTo(EarlierOperations));
    }

    [TestCase("does not expire")]
    [TestCase("`unauthenticated`")]
    [TestCase("second")]
    [TestCase("TLS")]
    public void The_description_has_a_section_on_credentials_that_says_what_no_schema_can(string said) =>
        Assert.That(Introduction.Section("Credentials"), Does.Contain(said));

    /// <summary>What a description has of the operations of version 0.6.0.</summary>
    private static IEnumerable<string?> EarlierOperationsOf(JsonObject json) =>
        Operation.All(json).Select(operation => operation.OperationId).Where(id => EarlierOperations.Contains(id));
}
