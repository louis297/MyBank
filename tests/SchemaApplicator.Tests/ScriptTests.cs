using System.Text;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R3: script names, numbers, hashes, and when a set is in order.</summary>
public sealed class ScriptTests
{
    [TestCase("0001_a.sql")]
    [TestCase("0002_a_b2.sql")]
    public void A_name_of_the_right_form_is_valid(string name)
    {
        Assert.That(Script.HasValidName(name), Is.True);
    }

    [TestCase("1_a.sql")]
    [TestCase("0001-a.sql")]
    [TestCase("0001_A.sql")]
    [TestCase("0001_a__b.sql")]
    [TestCase("0001_.sql")]
    [TestCase("0001_a.SQL")]
    [TestCase("0001_a.txt")]
    public void A_name_of_another_form_is_not_valid(string name)
    {
        Assert.That(Script.HasValidName(name), Is.False);
        Assert.That(new Script(name, []).Number, Is.Null);
    }

    [Test]
    public void A_name_of_101_characters_is_not_valid_and_one_of_100_is()
    {
        var hundred = "0001_" + new string('a', 91) + ".sql";
        var hundredAndOne = "0001_" + new string('a', 92) + ".sql";

        Assert.That(hundred, Has.Length.EqualTo(100));
        Assert.That(Script.HasValidName(hundred), Is.True);
        Assert.That(Script.HasValidName(hundredAndOne), Is.False);
    }

    [Test]
    public void The_number_is_the_four_digits()
    {
        Assert.That(new Script("0042_a.sql", []).Number, Is.EqualTo(42));
    }

    [Test]
    public void The_same_text_with_LF_and_with_CR_LF_has_one_hash()
    {
        var lf = new Script("0001_a.sql", Encoding.UTF8.GetBytes("CREATE SCHEMA a;\nGO\n"));
        var crlf = new Script("0001_a.sql", Encoding.UTF8.GetBytes("CREATE SCHEMA a;\r\nGO\r\n"));

        Assert.That(crlf.Hash, Is.EqualTo(lf.Hash));
        Assert.That(lf.Hash, Has.Length.EqualTo(32));
    }

    [Test]
    public void A_changed_character_gives_another_hash()
    {
        var one = new Script("0001_a.sql", Encoding.UTF8.GetBytes("CREATE SCHEMA a;\n"));
        var other = new Script("0001_a.sql", Encoding.UTF8.GetBytes("CREATE SCHEMA b;\n"));

        Assert.That(other.Hash, Is.Not.EqualTo(one.Hash));
    }

    [Test]
    public void A_line_added_at_the_end_gives_another_hash()
    {
        var one = new Script("0001_a.sql", Encoding.UTF8.GetBytes("CREATE SCHEMA a;\n"));
        var other = new Script("0001_a.sql", Encoding.UTF8.GetBytes("CREATE SCHEMA a;\n\n"));

        Assert.That(other.Hash, Is.Not.EqualTo(one.Hash));
    }

    [Test]
    public void A_set_numbered_1_2_3_is_in_order()
    {
        Assert.That(Set("0001_a.sql", "0002_b.sql", "0003_c.sql").OrderProblems(), Is.Empty);
    }

    [Test]
    public void An_empty_set_is_in_order()
    {
        Assert.That(Set().OrderProblems(), Is.Empty);
    }

    [Test]
    public void A_set_numbered_1_3_is_not_in_order_and_the_failure_names_the_missing_number()
    {
        Assert.That(Set("0001_a.sql", "0003_c.sql").OrderProblems(), Is.EqualTo(new[] { "no script is numbered 2" }));
    }

    [Test]
    public void A_set_with_two_scripts_numbered_2_is_not_in_order_and_the_failure_names_both_files()
    {
        Assert.That(
            Set("0001_a.sql", "0002_b.sql", "0002_c.sql").OrderProblems(),
            Is.EqualTo(new[] { "two or more scripts are numbered 2: 0002_b.sql, 0002_c.sql" }));
    }

    [Test]
    public void A_set_that_starts_at_2_is_not_in_order()
    {
        Assert.That(Set("0002_b.sql", "0003_c.sql").OrderProblems(), Is.EqualTo(new[] { "no script is numbered 1" }));
    }

    [Test]
    public void A_set_with_a_name_of_the_wrong_form_is_not_in_order()
    {
        Assert.That(
            Set("0001_a.sql", "0002-b.sql").OrderProblems(),
            Is.EqualTo(new[] { "0002-b.sql is not a name of the form NNNN_short_title.sql" }));
    }

    private static ScriptSet Set(params string[] names) => new(names.Select(name => new Script(name, [])));
}
