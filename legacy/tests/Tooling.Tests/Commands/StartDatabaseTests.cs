namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R22, R23: <c>start</c>, the database server.</summary>
public sealed class StartDatabaseTests : LegacyBankFixture
{
    [Test]
    public async Task A_first_start_makes_both_passwords_starts_db_and_creates_both_databases_in_order()
    {
        await Run("start");

        Assert.That(Store.Find(PasswordName.Database), Is.Not.Null);
        Assert.That(Store.Find(PasswordName.Api), Is.Not.Null);
        Assert.That(Docker.ComposeCalls.Take(4), Is.EqualTo(new[] { StartDb, ListDatabases, CreateTenants, CreateDefault }));
        Assert.That(Docker.Calls[0].Environment["MYBANK_LEGACY_DB_PASSWORD"], Is.EqualTo(Store.Find(PasswordName.Database)));
    }

    [Test]
    public async Task When_the_server_lists_fineract_tenants_only_fineract_default_is_created()
    {
        Databases.Add("fineract_tenants");

        await Run("start");

        Assert.That(Docker.ComposeCalls, Has.None.EqualTo(CreateTenants));
        Assert.That(Docker.ComposeCalls, Has.One.EqualTo(CreateDefault));
    }

    [Test]
    public async Task When_the_server_lists_both_databases_none_is_created()
    {
        Databases.AddRange(["fineract_tenants", "fineract_default"]);

        await Run("start");

        Assert.That(Docker.ComposeCalls, Has.None.Contains("createdb"));
    }

    [Test]
    public async Task When_the_database_server_does_not_start_the_command_exits_with_1_and_goes_no_further()
    {
        Failures[StartDb] = FakeDocker.Fails("container mybank-fineract-db is unhealthy");

        var exit = await Run("start");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("container mybank-fineract-db is unhealthy"));
        Assert.That(Docker.ComposeCalls, Is.EqualTo(new[] { StartDb }));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_a_database_cannot_be_created_the_command_exits_with_1_and_does_not_start_fineract()
    {
        Failures[CreateTenants] = FakeDocker.Fails("createdb: error: database creation failed");

        var exit = await Run("start");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Docker.ComposeCalls, Has.None.EqualTo(StartFineract));
    }

    [Test]
    public async Task When_Docker_cannot_be_started_start_says_so_and_exits_with_1()
    {
        Docker.Missing = true;

        var exit = await Run("start");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("Docker is missing"));
    }
}
