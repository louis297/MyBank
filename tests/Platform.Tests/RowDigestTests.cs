using System.Security.Cryptography;
using System.Text;

namespace MyBank.Platform.Tests;

/// <summary>CO2 R25: the table "How a value is written", each row of it, and the digest of rows.</summary>
public sealed class RowDigestTests
{
    private static IEnumerable<TestCaseData> Values()
    {
        yield return new TestCaseData("tinyint", (byte)3, "3");
        yield return new TestCaseData("smallint", (short)-7, "-7");
        yield return new TestCaseData("int", -42, "-42");
        yield return new TestCaseData("bigint", 9007199254740993L, "9007199254740993");
        yield return new TestCaseData("decimal(19,4)", 390609.25m, "390609.2500");
        yield return new TestCaseData("decimal(19,4)", -0.0001m, "-0.0001");
        yield return new TestCaseData("decimal(19,4)", 0m, "0.0000");
        yield return new TestCaseData("nvarchar(280)", "Aroha Ngāta", "Aroha Ngāta");
        yield return new TestCaseData("nvarchar(max)", "", "");
        yield return new TestCaseData("char(3)", "NZD", "NZD");
        yield return new TestCaseData("date", new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Unspecified), "2026-12-06");
        yield return new TestCaseData("datetimeoffset", new DateTimeOffset(2026, 12, 23, 1, 2, 3, TimeSpan.Zero), "2026-12-23T01:02:03.0000000Z");
        yield return new TestCaseData("datetimeoffset", new DateTimeOffset(2026, 12, 23, 14, 2, 3, TimeSpan.FromHours(13)).AddTicks(1), "2026-12-23T01:02:03.0000001Z");
        yield return new TestCaseData("binary(4)", new byte[] { 0x0a, 0xff, 0x00, 0x1f }, "0aff001f");
    }

    [TestCaseSource(nameof(Values))]
    public void A_value_is_one_byte_its_text_and_an_end(string columnType, object value, string text) =>
        Assert.That(DigestOf([(columnType, value)]), Is.EqualTo(Sha256($"1{text}\u001f\u001e")));

    [Test]
    public void Null_is_a_byte_of_its_own_and_not_an_empty_text()
    {
        Assert.That(DigestOf([("nvarchar(35)", null)]), Is.EqualTo(Sha256("0\u001f\u001e")));
        Assert.That(DigestOf([("nvarchar(35)", "")]), Is.EqualTo(Sha256("1\u001f\u001e")));
    }

    [Test]
    public void The_rows_follow_each_other_and_are_counted()
    {
        using var digest = new RowDigest();
        foreach (var (id, name) in new[] { (1, "a"), (2, (string?)null) })
        {
            digest.Value("int", id);
            digest.Value("nvarchar(10)", name);
            digest.EndRow();
        }

        Assert.That(digest.Rows, Is.EqualTo(2));
        Assert.That(digest.End(), Is.EqualTo(Sha256("11\u001f1a\u001f\u001e12\u001f0\u001f\u001e")));
    }

    [Test]
    public void A_table_with_no_row_has_the_digest_of_nothing()
    {
        using var digest = new RowDigest();

        Assert.That((digest.Rows, digest.End()), Is.EqualTo((0L, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")));
    }

    [TestCase("float")]
    [TestCase("bit")]
    [TestCase("decimal(23,8)")]
    [TestCase("datetime2")]
    public void A_column_of_another_type_is_a_fault(string columnType)
    {
        using var digest = new RowDigest();

        Assert.That(() => digest.Value(columnType, 1), Throws.InvalidOperationException.With.Message.Contains(columnType));
        Assert.That(() => digest.Value(columnType, null), Throws.InvalidOperationException, "also when the value is null");
    }

    private static string DigestOf(IReadOnlyList<(string Type, object? Value)> row)
    {
        using var digest = new RowDigest();
        foreach (var (type, value) in row)
        {
            digest.Value(type, value);
        }

        digest.EndRow();
        return digest.End();
    }

    private static string Sha256(string written) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(written)));
}
