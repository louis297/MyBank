using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH10 R35 and R37: the landed description, and when the check for breaking changes fails.</summary>
public sealed class LandedDescriptionTests
{
    [Test]
    public void The_real_landed_description_is_that_of_the_landed_version_and_nothing_breaks_from_it()
    {
        var version = ContractSet.Load(RepositoryRoot.Find()).Versions.Single();
        Assert.That(version.Landed?.Version, Is.EqualTo(VersionTable.Landed(RepositoryRoot.Find(), 1)));

        var (findings, failures) = ChangeCheck.Run(version);

        foreach (var finding in findings)
        {
            TestContext.Out.WriteLine(finding);
        }

        FailureAssert.None(failures);

        // Below 1.0.0 a later version may break a client, and then its findings are for a person to read. 0.8.0 breaks none (R38).
        if (version.Description!.Version == "0.8.0")
        {
            FailureAssert.None(findings);
        }
    }

    [Test]
    public void A_version_that_has_landed_without_its_description_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Delete(ContractCopy.Landed);

        FailureAssert.Has(copy.Check(), ContractCopy.Landed, "missing");
    }

    [Test]
    public void A_landed_description_while_nothing_has_landed_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.SetVersionRow($"`{copy.DescribedVersion}`", "none");

        FailureAssert.Has(copy.Check(), ContractCopy.Landed, "none");
    }

    [Test]
    public void A_landed_description_of_another_version_is_a_failure_that_names_both()
    {
        using var copy = ContractCopy.Make();
        copy.Land();
        copy.SetVersionRow($"`{copy.DescribedVersion}`", "`0.5.0`");

        FailureAssert.Has(copy.Check(), ContractCopy.Landed, copy.DescribedVersion, "0.5.0");
    }

    /// <summary>The landed description is held to CH1 R5 to R9 too: one fault for each of the checks that say so.</summary>
    [TestCase("servers", "servers")]
    [TestCase("nullable", "keyword nullable")]
    [TestCase("noStatus", "unavailable has no status")]
    public void A_landed_description_that_is_not_written_as_CH1_says_is_a_failure(string fault, string words)
    {
        using var copy = ContractCopy.Make();
        copy.EditDescription(json =>
        {
            switch (fault)
            {
                case "servers":
                    json["servers"] = new JsonArray(new JsonObject { ["url"] = "https://bank.example" });
                    break;
                case "nullable":
                    MadeUp.Schema(json, "Id")["nullable"] = true;
                    break;
                default:
                    json["x-error-kinds"]!["unavailable"] = new JsonArray();
                    break;
            }
        });
        copy.Land();

        FailureAssert.Has(copy.Check(), ContractCopy.Landed, words);
    }

    // ---- R37: when it fails ----

    [TestCase("0.9.0", "0.10.0", false)]
    [TestCase("0.9.0", "1.0.0", false)]
    [TestCase("1.0.0", "1.1.0", true)]
    [TestCase("1.1.0", "1.2.0", true)]
    public void A_change_that_breaks_a_client_fails_from_version_1_0_0_on(string landed, string described, bool fails)
    {
        using var copy = Pair(landed, described, json => MadeUp.Field(json, "ThingNote", "text")["maxLength"] = 139);

        var (findings, failures) = Run(copy);

        Assert.That(findings.Select(finding => (finding.File, finding.Place)), Is.EqualTo(new[] { (ContractCopy.Description, "components/schemas/ThingNote/properties/text") }));
        Assert.That(failures, Is.EqualTo(fails ? findings : []));
        Assert.That(copy.Check().Intersect(findings).Count(), Is.EqualTo(fails ? 1 : 0), "the check is one of the contract's");
    }

    [TestCase("0.9.0", "0.8.1")]
    [TestCase("1.1.0", "1.0.0")]
    public void A_described_version_below_the_landed_one_fails_at_every_version(string landed, string described)
    {
        using var copy = Pair(landed, described, _ => { });

        FailureAssert.Has(Run(copy).Failures, ContractCopy.Description, described, "below", landed);
    }

    [TestCase("0.9.0", 139)]
    [TestCase("0.9.0", 141)]
    [TestCase("1.0.0", 139)]
    [TestCase("1.0.0", 141)]
    public void Two_descriptions_of_one_version_that_differ_fail_at_every_version_whichever_way(string version, int maxLength)
    {
        using var copy = Pair(version, version, json => MadeUp.Field(json, "ThingNote", "text")["maxLength"] = maxLength);

        var failures = Run(copy).Failures;

        Assert.That(failures, Has.Count.EqualTo(1));
        FailureAssert.Has(failures, ContractCopy.Description, "ThingNote", version, "without a new version");
    }

    [TestCase("0.9.0")]
    [TestCase("1.0.0")]
    public void Two_descriptions_of_one_version_may_differ_in_a_text_for_a_person(string version)
    {
        using var copy = Pair(version, version, json => MadeUp.Field(json, "ThingNote", "text")["description"] = "Another text.");

        var (findings, failures) = Run(copy);

        FailureAssert.None(findings);
        FailureAssert.None(failures);
    }

    /// <summary>A copy with the made-up routes, whose description has landed under one version and has then been given another, and one change.</summary>
    private static ContractCopy Pair(string landed, string described, Action<JsonObject> change)
    {
        var copy = ContractCopy.Make().WithMadeUpRoutes();
        copy.SetDescribedVersion(described);
        copy.Land(landed);
        copy.EditDescription(change);
        return copy;
    }

    private static ChangeReport Run(ContractCopy copy) => ChangeCheck.Run(ContractSet.Load(copy.Root).Versions.Single());
}
