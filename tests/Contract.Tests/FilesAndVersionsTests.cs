namespace MyBank.Contract.Tests;

/// <summary>CH1 R1 to R4: the files of docs/contracts, the table of versions, the changelog, and the versions agree.</summary>
public sealed class FilesAndVersionsTests
{
    private const string VersionRow = "| 1 | [v1/](v1/) | `0.1.0` | none |";

    [Test]
    public void An_unchanged_copy_gives_no_failure()
    {
        using var copy = ContractCopy.Make();
        FailureAssert.None(copy.Check());
    }

    [Test]
    public void A_file_beside_the_readme_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write("docs/contracts/notes.txt", "Notes.\n");

        FailureAssert.Has(copy.Check(), "docs/contracts/notes.txt");
    }

    [Test]
    public void A_file_beside_the_description_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Write("docs/contracts/v1/notes.txt", "Notes.\n");

        FailureAssert.Has(copy.Check(), "docs/contracts/v1/notes.txt");
    }

    [Test]
    public void A_folder_with_no_row_in_the_table_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.CreateFolder("docs/contracts/v2");

        FailureAssert.Has(copy.Check(), "docs/contracts/v2", "no row");
    }

    [Test]
    public void A_row_with_no_folder_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Readme, VersionRow, VersionRow + "\n| 2 | [v2/](v2/) | `2.0.0` | none |");

        FailureAssert.Has(copy.Check(), ContractCopy.Readme, "v2/", "no folder");
    }

    [Test]
    public void A_readme_without_front_matter_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        var text = copy.Read(ContractCopy.Readme);
        copy.Write(ContractCopy.Readme, text[(text.IndexOf("\n---\n", 4, StringComparison.Ordinal) + 5)..]);

        FailureAssert.Has(copy.Check(), ContractCopy.Readme, "front matter");
    }

    [Test]
    public void A_readme_with_the_status_draft_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Readme, "status: note", "status: draft");

        FailureAssert.Has(copy.Check(), ContractCopy.Readme, "status", "draft");
    }

    [Test]
    public void A_described_version_that_is_not_the_descriptions_is_a_failure_that_names_both()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Readme, VersionRow, "| 1 | [v1/](v1/) | `0.2.0` | none |");

        FailureAssert.Has(copy.Check(), ContractCopy.Readme, "0.2.0", "0.1.0");
    }

    [Test]
    public void A_changelog_whose_first_heading_is_not_the_described_version_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Changelog, "## 0.1.0", "## 0.0.9");

        FailureAssert.Has(copy.Check(), ContractCopy.Changelog, "0.0.9", "0.1.0");
    }

    [Test]
    public void Headings_that_are_not_newest_first_are_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Append(ContractCopy.Changelog, "\n## 0.2.0\n\nBrought by CH3.\n");

        FailureAssert.Has(copy.Check(), ContractCopy.Changelog, "0.2.0", "newest first");
    }

    [TestCase("0.1")]
    [TestCase("01.0.0")]
    [TestCase("0.0.1 and more")]
    public void A_heading_that_is_not_a_version_is_a_failure(string heading)
    {
        using var copy = ContractCopy.Make();
        copy.Append(ContractCopy.Changelog, $"\n## {heading}\n\nText.\n");

        FailureAssert.Has(copy.Check(), ContractCopy.Changelog, heading, "not a version");
    }

    [Test]
    public void A_landed_version_above_the_described_one_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Readme, VersionRow, "| 1 | [v1/](v1/) | `0.1.0` | `0.2.0` |");

        FailureAssert.Has(copy.Check(), ContractCopy.Readme, "0.2.0", "above");
    }

    [Test]
    public void A_landed_version_with_no_heading_in_the_changelog_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Readme, VersionRow, "| 1 | [v1/](v1/) | `0.1.0` | `0.0.1` |");

        FailureAssert.Has(copy.Check(), ContractCopy.Readme, "0.0.1", "heading");
    }

    [Test]
    public void The_landed_version_none_is_no_failure()
    {
        using var copy = ContractCopy.Make();

        Assert.That(copy.Read(ContractCopy.Readme), Does.Contain(VersionRow));
        FailureAssert.None(copy.Check());
    }

    [Test]
    public void A_landed_version_that_is_the_described_one_is_no_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Readme, VersionRow, "| 1 | [v1/](v1/) | `0.1.0` | `0.1.0` |");

        FailureAssert.None(copy.Check());
    }

    [Test]
    public void A_version_2_0_0_in_v1_is_a_failure()
    {
        using var copy = ContractCopy.Make();
        copy.Replace(ContractCopy.Readme, VersionRow, "| 1 | [v1/](v1/) | `2.0.0` | none |");
        copy.Replace(ContractCopy.Description, "  version: 0.1.0", "  version: 2.0.0");
        copy.Replace(ContractCopy.Changelog, "## 0.1.0", "## 2.0.0");

        FailureAssert.Has(copy.Check(), ContractCopy.Readme, "2.0.0", "major");
    }

    [Test]
    public void Two_things_wrong_give_two_failures()
    {
        using var copy = ContractCopy.Make();
        copy.Write("docs/contracts/notes.txt", "Notes.\n");
        copy.Replace(ContractCopy.Readme, "status: note", "status: draft");

        Assert.That(copy.Check(), Has.Count.EqualTo(2), string.Join("\n", copy.Check()));
    }
}
