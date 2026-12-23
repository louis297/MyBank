using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH7, Test list, R1 to R5: what the contract's files say of a credential, with no bank.</summary>
public sealed class CredentialFilesTests
{
    private static readonly JsonObject Json = Description.Read(RepositoryRoot.Find(), ContractPaths.Description(1)).Json!;

    [Test]
    public void The_description_has_the_one_security_scheme_credential_for_every_route()
    {
        var schemes = Json["components"]!["securitySchemes"]!.AsObject();

        Assert.That(schemes.Select(scheme => scheme.Key), Is.EqualTo(new[] { "credential" }));
        Assert.That(((string?)schemes["credential"]!["type"], (string?)schemes["credential"]!["scheme"]), Is.EqualTo(("http", "bearer")));
        Assert.That(Json["security"]!.AsArray().Select(security => security!.ToJsonString()), Is.EqualTo(new[] { """{"credential":[]}""" }));
    }

    [Test]
    public void A_credential_adds_no_operation()
    {
        Assert.That(
            Operation.All(Json).Select(operation => operation.OperationId),
            Is.EquivalentTo(new[] { "listEntries", "sendPaymentInstruction", "sendReturnInstruction" }));
    }

    [TestCase("does not expire")]
    [TestCase("`unauthenticated`")]
    [TestCase("second")]
    [TestCase("TLS")]
    public void The_description_has_a_section_on_credentials_that_says_what_no_schema_can(string said) =>
        Assert.That(Introduction.Section("Credentials"), Does.Contain(said));
}
