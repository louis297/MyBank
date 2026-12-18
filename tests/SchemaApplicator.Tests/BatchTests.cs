namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R13: where a script is split into batches.</summary>
public sealed class BatchTests
{
    [Test]
    public void A_line_that_holds_only_GO_splits_and_each_batch_knows_its_first_line()
    {
        var batches = Batches.Split("CREATE SCHEMA a;\nGO\nCREATE SCHEMA b;\n");

        Assert.That(batches, Is.EqualTo(new[]
        {
            new Batch(1, "CREATE SCHEMA a;\n"),
            new Batch(3, "CREATE SCHEMA b;\n"),
        }));
    }

    [TestCase("go")]
    [TestCase("Go")]
    [TestCase("gO")]
    [TestCase("  GO")]
    [TestCase("GO\t")]
    [TestCase(" \t GO \t ")]
    public void GO_in_any_letter_case_with_spaces_and_tabs_around_it_splits(string line)
    {
        var batches = Batches.Split($"SELECT 1;\n{line}\nSELECT 2;\n");

        Assert.That(batches.Select(batch => batch.Text.Trim()), Is.EqualTo(new[] { "SELECT 1;", "SELECT 2;" }));
    }

    [TestCase("GOTO done;")]
    [TestCase("-- GO")]
    [TestCase("GO 2")]
    [TestCase("GO;")]
    public void A_line_that_holds_GO_and_more_does_not_split(string line)
    {
        Assert.That(Batches.Split($"SELECT 1;\n{line}\nSELECT 2;\n"), Has.Count.EqualTo(1));
    }

    [Test]
    public void A_batch_with_nothing_but_white_space_is_not_sent()
    {
        var batches = Batches.Split("\nGO\nSELECT 1;\nGO\n  \t\nGO\nGO\nSELECT 2;\nGO\n\n");

        Assert.That(batches, Is.EqualTo(new[]
        {
            new Batch(3, "SELECT 1;\n"),
            new Batch(9, "SELECT 2;\n"),
        }));
    }

    [Test]
    public void CR_LF_line_ends_split_the_same_way()
    {
        var batches = Batches.Split("SELECT 1;\r\nGO\r\nSELECT 2;\r\n");

        Assert.That(batches.Select(batch => (batch.Line, batch.Text.Trim())), Is.EqualTo(new[] { (1, "SELECT 1;"), (3, "SELECT 2;") }));
    }
}
