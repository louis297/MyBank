using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R31: <c>restore</c>.</summary>
public sealed class RestoreTests : LegacyBankFixture
{
    private const string StopFineract = "stop fineract";

    private string Source => Path.Combine(Folder.Path, "backups", "first");

    private string ManifestPath => Path.Combine(Source, "backup.json");

    private static string Drop(string database) => $"exec -T db dropdb -U fineract --if-exists --force {database}";

    private static string Create(string database) => $"exec -T db createdb -U fineract -O fineract {database}";

    private static string Load(string database) => $"exec -T db pg_restore -U fineract -d {database} --exit-on-error";

    /// <summary>Makes a backup in <see cref="Source"/> and forgets what was asked of Docker and Fineract for it.</summary>
    [SetUp]
    public async Task MakeBackup()
    {
        Databases.AddRange(["fineract_tenants", "fineract_default"]);
        Assert.That(await Run("backup", Source), Is.EqualTo(Command.Done), Error.ToString());
        Docker.Forget();
        Output.GetStringBuilder().Clear();
    }

    private async Task<int> Restore()
    {
        var run = Run("restore", Source);
        await Time.RunUntil(run, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(700));
        return await run;
    }

    private void EditManifest(Action<JsonObject> edit)
    {
        var manifest = JsonNode.Parse(File.ReadAllText(ManifestPath))!.AsObject();
        edit(manifest);
        File.WriteAllText(ManifestPath, manifest.ToJsonString());
    }

    [Test]
    public async Task A_restore_stops_fineract_loads_each_dump_and_starts_fineract_again()
    {
        var exit = await Restore();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Docker.ComposeCalls.SkipWhile(call => call == Config), Is.EqualTo(new[]
        {
            StopFineract, StartDb,
            Drop("fineract_tenants"), Create("fineract_tenants"), Load("fineract_tenants"),
            Drop("fineract_default"), Create("fineract_default"), Load("fineract_default"),
            StartFineract,
        }));
        Assert.That(Docker.Calls.Single(call => call.Compose == Load("fineract_tenants")).Input, Is.EqualTo(Dumps["fineract_tenants"]));
        Assert.That(Docker.Calls.Single(call => call.Compose == Load("fineract_default")).Input, Is.EqualTo(Dumps["fineract_default"]));
        Assert.That(HealthRequests, Is.Not.Empty);
        Assert.That(ApiRequests, Is.EqualTo(new[] { "POST /authentication" }));
        Assert.That(OutputLines.Last(), Is.EqualTo("http://127.0.0.1:14480/fineract-provider/api/v1"));
    }

    private static IEnumerable<TestCaseData> NotABackup()
    {
        yield return new TestCaseData((Action<RestoreTests>)(test => File.Delete(test.ManifestPath)), "backup.json").SetName("No manifest");
        yield return new TestCaseData((Action<RestoreTests>)(test => test.EditManifest(manifest => manifest["form"] = 2)), "form 2").SetName("A manifest of form 2");
        yield return new TestCaseData((Action<RestoreTests>)(test => test.EditManifest(manifest => manifest["dumps"]!.AsArray().RemoveAt(1))), "fineract_default").SetName("A manifest that names one database");
        yield return new TestCaseData((Action<RestoreTests>)(test => test.EditManifest(manifest => manifest["dumps"]!.AsArray().Add(new JsonObject
        {
            ["database"] = "fineract_extra", ["file"] = "fineract_extra.dump", ["bytes"] = 1, ["sha256"] = "00",
        }))), "fineract_extra").SetName("A manifest that names a third database");
        yield return new TestCaseData((Action<RestoreTests>)(test => test.EditManifest(manifest =>
        {
            var dumps = manifest["dumps"]!.AsArray();
            dumps.Add(dumps[0]!.DeepClone());
        })), "more than one dump of fineract_tenants").SetName("A manifest that names a database twice");
        yield return new TestCaseData((Action<RestoreTests>)(test => File.Delete(Path.Combine(test.Source, "fineract_default.dump"))), "fineract_default.dump").SetName("A dump that is missing");
        yield return new TestCaseData((Action<RestoreTests>)(test => test.ChangeDump(bytes => bytes[^1] ^= 0xff)), "fineract_tenants.dump").SetName("A dump with one byte changed");
        yield return new TestCaseData((Action<RestoreTests>)(test => test.ChangeDump(bytes => bytes[..^1])), "fineract_tenants.dump").SetName("A dump that is shorter");
        yield return new TestCaseData((Action<RestoreTests>)(test => test.Images["fineract"] = "apache/fineract@sha256:1111111111111111111111111111111111111111111111111111111111111111"), "fineract").SetName("An image that differs from the one Compose names");
    }

    private void ChangeDump(Func<byte[], byte[]> change)
    {
        var path = Path.Combine(Source, "fineract_tenants.dump");
        File.WriteAllBytes(path, change(File.ReadAllBytes(path)));
    }

    private void ChangeDump(Action<byte[]> change) => ChangeDump(bytes =>
    {
        change(bytes);
        return bytes;
    });

    [TestCaseSource(nameof(NotABackup))]
    public async Task A_folder_that_is_not_a_backup_is_refused_and_only_the_images_are_asked(Action<RestoreTests> spoil, string named)
    {
        spoil(this);

        var exit = await Restore();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain(named));
        Assert.That(Docker.ComposeCalls, Is.All.EqualTo(Config));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task Two_things_wrong_with_a_folder_are_both_reported()
    {
        ChangeDump(bytes => bytes[0] ^= 0xff);
        Images["db"] = "postgres@sha256:2222222222222222222222222222222222222222222222222222222222222222";

        var exit = await Restore();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("fineract_tenants.dump").And.Contain("postgres@sha256:2222"));
    }

    [Test]
    public async Task When_the_first_load_fails_the_command_says_the_databases_are_not_a_bank_and_goes_no_further()
    {
        Failures[Load("fineract_tenants")] = FakeDocker.Fails("pg_restore: error: could not execute query");

        var exit = await Restore();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("not a bank").And.Contain("pg_restore: error: could not execute query"));
        Assert.That(Docker.ComposeCalls, Has.None.EqualTo(Load("fineract_default")).And.None.EqualTo(StartFineract));
        Assert.That(Network.Sent, Is.Empty);
    }
}
