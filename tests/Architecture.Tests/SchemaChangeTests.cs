using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>CH2 R15: only the schema applicator changes the schema. No code creates or drops a database or migrates one.</summary>
public sealed class SchemaChangeTests
{
    private const string Facade = "Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade";
    private const string Extensions = "Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions";

    [TestCase("public bool A(Microsoft.EntityFrameworkCore.DbContext context) => context.Database.EnsureCreated();", Facade + ".EnsureCreated()")]
    [TestCase("public Task<bool> A(Microsoft.EntityFrameworkCore.DbContext context) => context.Database.EnsureCreatedAsync();", Facade + ".EnsureCreatedAsync(System.Threading.CancellationToken)")]
    [TestCase("public bool A(Microsoft.EntityFrameworkCore.DbContext context) => context.Database.EnsureDeleted();", Facade + ".EnsureDeleted()")]
    [TestCase("public Task<bool> A(Microsoft.EntityFrameworkCore.DbContext context) => context.Database.EnsureDeletedAsync();", Facade + ".EnsureDeletedAsync(System.Threading.CancellationToken)")]
    [TestCase("public void A(Microsoft.EntityFrameworkCore.DbContext context) => Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.Migrate(context.Database);", Extensions + ".Migrate(" + Facade + ")")]
    [TestCase("public Task A(Microsoft.EntityFrameworkCore.DbContext context) => Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.MigrateAsync(context.Database);", Extensions + ".MigrateAsync(" + Facade + ", System.Threading.CancellationToken)")]
    [TestCase("public Func<bool> A(Microsoft.EntityFrameworkCore.DbContext context) => () => context.Database.EnsureCreated();", Facade + ".EnsureCreated()")]
    public void A_call_that_changes_the_schema_is_a_failure(string members, string member)
    {
        using var code = CodeCase.Clean().Add("Payments", Type("MyBank.Payments", members));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Payments"), "MyBank.Payments.Case", member, "ADR 0002 point 22"),
        }));
    }

    [TestCase("Primitives")]
    [TestCase("BankApi")]
    public void Every_project_is_checked(string project)
    {
        using var code = CodeCase.Clean().Add(
            project, Type($"MyBank.{project}", "public bool A(Microsoft.EntityFrameworkCore.DbContext context) => context.Database.EnsureCreated();"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src(project), $"MyBank.{project}.Case", Facade + ".EnsureCreated()", "ADR 0002 point 22"),
        }));
    }

    [Test]
    public void A_call_that_only_connects_is_no_failure()
    {
        using var code = CodeCase.Clean().Add(
            "Payments", Type("MyBank.Payments", "public bool A(Microsoft.EntityFrameworkCore.DbContext context) => context.Database.CanConnect();"));

        Assert.That(code.Failures(), Is.Empty);
    }
}
