using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R29, R30: <c>backup</c>.</summary>
public sealed class BackupTests : LegacyBankFixture
{
    private string Target => Path.Combine(Folder.Path, "backups", "first");

    [SetUp]
    public void BothDatabases() => Databases.AddRange(["fineract_tenants", "fineract_default"]);

    [Test]
    public async Task A_backup_writes_both_dumps_and_a_manifest_and_does_not_stop_Fineract()
    {
        var exit = await Run("backup", Target);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(File.ReadAllBytes(Path.Combine(Target, "fineract_tenants.dump")), Is.EqualTo(Dumps["fineract_tenants"]));
        Assert.That(File.ReadAllBytes(Path.Combine(Target, "fineract_default.dump")), Is.EqualTo(Dumps["fineract_default"]));
        Assert.That(Directory.GetFiles(Target).Select(Path.GetFileName), Is.EquivalentTo(new[] { "fineract_tenants.dump", "fineract_default.dump", "backup.json" }));

        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(Target, "backup.json")))!.AsObject();
        Assert.That(manifest.Select(property => property.Key), Is.EqualTo(new[] { "form", "images", "dumps" }));
        Assert.That(manifest["form"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(manifest["images"]!["db"]!.GetValue<string>(), Is.EqualTo(DbImage));
        Assert.That(manifest["images"]!["fineract"]!.GetValue<string>(), Is.EqualTo(FineractImage));
        var dumps = manifest["dumps"]!.AsArray();
        Assert.That(dumps.Select(dump => dump!["database"]!.GetValue<string>()), Is.EqualTo(new[] { "fineract_tenants", "fineract_default" }));
        foreach (var dump in dumps)
        {
            var database = dump!["database"]!.GetValue<string>();
            Assert.That(dump["file"]!.GetValue<string>(), Is.EqualTo(database + ".dump"));
            Assert.That(dump["bytes"]!.GetValue<long>(), Is.EqualTo(Dumps[database].Length));
            Assert.That(dump["sha256"]!.GetValue<string>(), Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(Dumps[database]))));
        }

        Assert.That(Docker.ComposeCalls, Has.None.StartsWith("stop").And.None.StartsWith("down"));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task The_manifest_holds_no_time()
    {
        var second = Path.Combine(Folder.Path, "backups", "second");

        await Run("backup", Target);
        Time.Advance(TimeSpan.FromHours(1));
        await Run("backup", second);

        Assert.That(File.ReadAllText(Path.Combine(second, "backup.json")), Is.EqualTo(File.ReadAllText(Path.Combine(Target, "backup.json"))));
    }

    [Test]
    public async Task A_backup_into_an_empty_folder_is_carried_out()
    {
        Directory.CreateDirectory(Target);

        Assert.That(await Run("backup", Target), Is.EqualTo(Command.Done), Error.ToString());
    }

    [Test]
    public async Task A_folder_that_holds_a_file_is_refused_and_nothing_is_written()
    {
        Directory.CreateDirectory(Target);
        File.WriteAllText(Path.Combine(Target, "notes.txt"), "keep");

        var exit = await Run("backup", Target);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Directory.GetFiles(Target).Select(Path.GetFileName), Is.EqualTo(new[] { "notes.txt" }));
        Assert.That(Docker.Calls, Is.Empty);
    }

    [Test]
    public async Task A_folder_inside_the_working_tree_is_refused_and_nothing_is_written()
    {
        var inside = Path.Combine(Repository, "backups", "first");

        var exit = await Run("backup", inside);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("repository"));
        Assert.That(Directory.Exists(Path.Combine(Repository, "backups")), Is.False);
    }

    [Test]
    public async Task A_database_server_that_is_not_running_is_refused_and_nothing_is_written()
    {
        Failures[ListDatabases] = FakeDocker.Fails("service \"db\" is not running");

        var exit = await Run("backup", Target);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("not running"));
        Assert.That(Directory.Exists(Target), Is.False);
    }

    [Test]
    public async Task A_database_server_that_lacks_a_database_is_refused_and_nothing_is_written()
    {
        Databases.Remove("fineract_default");

        var exit = await Run("backup", Target);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("fineract_default"));
        Assert.That(Directory.Exists(Target), Is.False);
    }

    [Test]
    public async Task When_the_dump_of_the_second_database_fails_the_folder_has_no_manifest()
    {
        Failures[Dump("fineract_default")] = FakeDocker.Fails("pg_dump: error: connection failed");

        var exit = await Run("backup", Target);

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("pg_dump: error: connection failed"));
        Assert.That(File.Exists(Path.Combine(Target, "backup.json")), Is.False);
    }
}
