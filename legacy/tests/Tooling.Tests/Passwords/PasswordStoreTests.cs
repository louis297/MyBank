namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R12: the password store.</summary>
public sealed class PasswordStoreTests
{
    private TestFolder _folder = null!;

    [SetUp]
    public void MakeFolder() => _folder = new TestFolder();

    [TearDown]
    public void RemoveFolder() => _folder.Dispose();

    private string StorePath => System.IO.Path.Combine(_folder.Path, "mybank-legacy", "passwords.json");

    [Test]
    public void With_no_file_a_password_is_made_written_and_given_back_and_then_the_same_one_is_given()
    {
        var store = new PasswordStore(StorePath, CryptographicRandom.Instance);

        var first = store.Get(PasswordName.Database);
        var written = File.ReadAllText(StorePath);
        var second = store.Get(PasswordName.Database);

        Assert.That(first, Has.Length.EqualTo(PasswordMaker.Length));
        Assert.That(written, Does.Contain($"\"database\": \"{first}\""));
        Assert.That(second, Is.EqualTo(first));
        Assert.That(File.ReadAllText(StorePath), Is.EqualTo(written));
    }

    [Test]
    public void With_a_file_that_holds_database_alone_asking_for_api_adds_it_and_keeps_database()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, """{ "database": "Kf7-qLm2Xc9RtYb4Wn8ZpA3s" }""");
        var store = new PasswordStore(StorePath, CryptographicRandom.Instance);

        var api = store.Get(PasswordName.Api);

        var reread = new PasswordStore(StorePath, CryptographicRandom.Instance);
        Assert.That(reread.Get(PasswordName.Database), Is.EqualTo("Kf7-qLm2Xc9RtYb4Wn8ZpA3s"));
        Assert.That(reread.Get(PasswordName.Api), Is.EqualTo(api));
        Assert.That(api, Is.Not.EqualTo("Kf7-qLm2Xc9RtYb4Wn8ZpA3s").And.Length.EqualTo(PasswordMaker.Length));
    }

    [Test]
    public void The_folder_is_made_when_it_is_missing()
    {
        var store = new PasswordStore(StorePath, CryptographicRandom.Instance);

        store.Get(PasswordName.Api);

        Assert.That(File.Exists(StorePath), Is.True);
    }

    [Test]
    public void The_file_can_be_read_and_written_by_its_owner_only()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows has no file modes.");
        }

        var store = new PasswordStore(StorePath, CryptographicRandom.Instance);

        store.Get(PasswordName.Api);

        if (!OperatingSystem.IsWindows())
        {
            Assert.That(File.GetUnixFileMode(StorePath), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
        }
    }

    [TestCase("not JSON: Secret-Text-1")]
    [TestCase("""["Secret-Text-1"]""")]
    [TestCase("""{ "database": 12345, "api": "Secret-Text-1" }""")]
    public void A_file_that_cannot_be_read_is_a_failure_that_names_it_and_repeats_none_of_its_text(string text)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, text);
        var store = new PasswordStore(StorePath, CryptographicRandom.Instance);

        var failure = Assert.Throws<ToolingException>(() => store.Get(PasswordName.Database));

        Assert.That(failure!.Message, Does.Contain(StorePath));
        Assert.That(failure.ToString(), Does.Not.Contain("Secret-Text-1").And.Not.Contain("12345"));
        Assert.That(File.ReadAllText(StorePath), Is.EqualTo(text));
    }
}
