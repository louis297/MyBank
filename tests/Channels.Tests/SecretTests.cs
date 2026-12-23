using System.Security.Cryptography;
using System.Text;
using MyBank.Channels.Domain;

namespace MyBank.Channels.Tests;

/// <summary>CH7 R7, R8 and R10: the credential id, the secret and its hash.</summary>
public class SecretTests
{
    private static readonly byte[] Id = [.. Enumerable.Range(0, 16).Select(n => (byte)(n * 17))];
    private static readonly byte[] Random = [.. Enumerable.Range(0, 32).Select(n => (byte)(255 - n))];

    private static string Good => Secret.Make(Id, Random).Text;

    [Test]
    public void A_secret_is_its_credential_id_a_point_and_43_characters_that_the_contract_allows()
    {
        var secret = Secret.Make(Id, Random);

        Assert.That(secret.Text, Does.Match("^[0-9a-f]{32}[.][A-Za-z0-9_-]{43}$"));
        Assert.That(secret.Text, Is.EqualTo("00112233445566778899aabbccddeeff.__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eA"));
        Assert.That(secret.Text, Has.Length.EqualTo(76).And.Length.LessThanOrEqualTo(200));
        Assert.That(secret.Id.Text, Is.EqualTo("00112233445566778899aabbccddeeff"));
    }

    [Test]
    public void The_same_bytes_make_the_same_secret_and_other_bytes_another()
    {
        Assert.That(Good, Is.Not.Empty.And.EqualTo(Secret.Make(Id, Random).Text));
        Assert.That(Secret.Make(Id, new byte[32]).Text, Is.Not.EqualTo(Good));
        Assert.That(Secret.Make(new byte[16], Random).Text, Is.Not.EqualTo(Good));
    }

    [Test]
    public void Reading_what_was_made_gives_its_credential_id_and_the_hash_of_its_76_characters()
    {
        var made = Secret.Make(Id, Random);

        Assert.That(Secret.TryOf(made.Text, out var read), Is.True);

        Assert.That(read!.Id, Is.EqualTo(made.Id));
        Assert.That(read.Hash.ToBytes(), Is.EqualTo(SHA256.HashData(Encoding.ASCII.GetBytes(made.Text))).And.EqualTo(made.Hash.ToBytes()));
        Assert.That(read.Hash.Matches(made.Hash), Is.True);
    }

    [Test]
    public void Two_texts_that_decode_alike_are_two_secrets()
    {
        // The last character of 43 carries two bits that belong to no byte: "A" and "B" there decode to the same 32 bytes.
        Assert.That(Good, Does.EndWith("A"));
        Assert.That(Secret.TryOf(Good[..^1] + "B", out var other), Is.True);

        Assert.That(other!.Hash.Matches(Secret.Make(Id, Random).Hash), Is.False);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("00112233445566778899aabbccddeeff.__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4e", TestName = "Text of 75 characters is no secret")]
    [TestCase("00112233445566778899aabbccddeeff.__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eAA", TestName = "Text of 77 characters is no secret")]
    [TestCase("00112233445566778899Aabbccddeeff.__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eA", TestName = "A capital letter in the credential id is no secret")]
    [TestCase("00112233445566778899aabbccddeeff,__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eA", TestName = "A comma for the point is no secret")]
    [TestCase("00112233445566778899aabbccddeeff.+_79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eA", TestName = "A plus sign is no secret")]
    [TestCase("00112233445566778899aabbccddeeff./_79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eA", TestName = "A slash is no secret")]
    [TestCase("00112233445566778899aabbccddeeff.__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4e=", TestName = "An equals sign is no secret")]
    [TestCase(" 0112233445566778899aabbccddeeff.__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eA", TestName = "A space at the start is no secret")]
    [TestCase("\uFF10" + "0112233445566778899aabbccddeeff.__79_Pv6-fj39vX08_Lx8O_u7ezr6uno5-bl5OPi4eA", TestName = "A digit of another script is no secret")]
    public void Text_in_another_form_is_no_secret(string? text)
    {
        Assert.That(Secret.TryOf(text, out var secret), Is.False);
        Assert.That(secret, Is.Null);
    }

    [Test]
    public void Hashes_that_differ_in_the_first_or_the_last_byte_do_not_match()
    {
        var bytes = SHA256.HashData(Id);
        var first = bytes.ToArray();
        first[0] ^= 1;
        var last = bytes.ToArray();
        last[^1] ^= 1;

        Assert.That(SecretHash.Of(bytes).Matches(SecretHash.Of([.. bytes])), Is.True);
        Assert.That(SecretHash.Of(bytes).Matches(SecretHash.Of(first)), Is.False);
        Assert.That(SecretHash.Of(bytes).Matches(SecretHash.Of(last)), Is.False);
    }

    [Test]
    public void A_secret_written_as_text_gives_its_credential_id_alone() =>
        Assert.That($"{Secret.Make(Id, Random)}", Is.EqualTo("the secret of 00112233445566778899aabbccddeeff"));

    [TestCase("00112233445566778899aabbccddeeff", true)]
    [TestCase("00112233445566778899aabbccddeef", false)]
    [TestCase("00112233445566778899aabbccddeefff", false)]
    [TestCase("00112233445566778899AABBCCDDEEFF", false)]
    [TestCase("0011223344556677-899aabbccddeeff", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void A_credential_id_is_32_hexadecimal_digits_in_lower_case(string? text, bool isOne)
    {
        Assert.That(CredentialId.TryOf(text, out var id), Is.EqualTo(isOne));
        Assert.That(id?.Text, Is.EqualTo(isOne ? text : null));
    }
}
