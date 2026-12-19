using System.Text.RegularExpressions;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R13: a password.</summary>
public sealed class PasswordMakerTests
{
    /// <summary>The password policy that is active in Fineract 1.16.1 (its changelog part 0152).</summary>
    private const string FineractPolicy = @"^(?!.*(.)\1)(?!.*\s)(?=.*\d)(?=.*[a-z])(?=.*[A-Z])(?=.*[^\w\s]).{12,50}$";

    private const int Count = 1000;

    [Test]
    public void A_thousand_passwords_each_have_the_form_of_R13_and_match_Fineracts_policy()
    {
        for (var i = 0; i < Count; i++)
        {
            var password = PasswordMaker.Make(CryptographicRandom.Instance);

            Assert.That(password, Has.Length.EqualTo(24));
            Assert.That(password, Does.Match("^[A-Za-z0-9-]+$"));
            Assert.That(password, Does.Match("[A-Z]"));
            Assert.That(password, Does.Match("[a-z]"));
            Assert.That(password, Does.Match("[0-9]"));
            Assert.That(password, Does.Contain("-"));
            Assert.That(char.IsAsciiLetter(password[0]), Is.True, password);
            Assert.That(HasRepeat(password), Is.False, password);
            Assert.That(Regex.IsMatch(password, FineractPolicy), Is.True, password);
        }
    }

    [Test]
    public void A_thousand_passwords_are_all_different()
    {
        var passwords = Enumerable.Range(0, Count).Select(_ => PasswordMaker.Make(CryptographicRandom.Instance));

        Assert.That(passwords.Distinct().Count(), Is.EqualTo(Count));
    }

    [Test]
    public void A_source_that_would_give_two_equal_characters_in_a_row_gives_none()
    {
        // The first 24 numbers are all 0: a password that took each character from the same place would be 24 equal ones.
        var password = PasswordMaker.Make(new RiggedRandom(zeros: PasswordMaker.Length, then: new Random(7)));

        Assert.That(password, Has.Length.EqualTo(24));
        Assert.That(HasRepeat(password), Is.False, password);
    }

    private static bool HasRepeat(string password) =>
        password.Zip(password.Skip(1)).Any(pair => pair.First == pair.Second);

    private sealed class RiggedRandom(int zeros, Random then) : IRandomSource
    {
        private int _given;

        public int Next(int bound) => _given++ < zeros ? 0 : then.Next(bound);
    }
}
