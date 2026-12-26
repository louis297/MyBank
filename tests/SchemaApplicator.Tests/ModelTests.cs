using MyBank.Channels.Store;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Eod.Store;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Store;
using MyBank.Payments.Store;
using MyBank.SchemaApplicator.Tests.Checks;
using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>CH2 R13: each model against the database.</summary>
public sealed class ModelTests
{
    private const string Channels = "Channels";

    [Test]
    public void The_test_finds_the_DbContext_of_each_module_by_itself()
    {
        Assert.That(ModelCheck.Discover(), Has.Member(new ContextUnderTest(typeof(ChannelsDbContext), Channels)));
        Assert.That(ModelCheck.Discover(), Has.Member(new ContextUnderTest(typeof(PaymentsDbContext), "Payments")));
        Assert.That(ModelCheck.Discover(), Has.Member(new ContextUnderTest(typeof(LedgerDbContext), "Core.Ledger")));
        Assert.That(ModelCheck.Discover(), Has.Member(new ContextUnderTest(typeof(AccountsDbContext), "Core.Accounts")));
        Assert.That(ModelCheck.Discover(), Has.Member(new ContextUnderTest(typeof(ProductsDbContext), "Core.Products")));
        Assert.That(ModelCheck.Discover(), Has.Member(new ContextUnderTest(typeof(InterestDbContext), "Core.Interest")));
        Assert.That(ModelCheck.Discover(), Has.Member(new ContextUnderTest(typeof(EodDbContext), "Core.Eod")));
    }

    [Test]
    public async Task Every_real_DbContext_passes()
    {
        var failures = await Check(ModelCheck.Discover());

        Assert.That(failures, Is.Empty);
    }

    [Test]
    public async Task A_made_up_context_as_the_table_is_passes()
    {
        Assert.That(await Check(Made<SoundFeedContext>()), Is.Empty);
    }

    private static IEnumerable<TestCaseData> OneColumnWrong()
    {
        yield return new TestCaseData(typeof(MissingColumnContext), "Missing").SetName("A column the table lacks");
        yield return new TestCaseData(typeof(NvarcharCurrencyContext), "Currency").SetName("Currency as nvarchar(3)");
        yield return new TestCaseData(typeof(LongerAccountNumberContext), "AccountNumber").SetName("AccountNumber as nvarchar(20)");
        yield return new TestCaseData(typeof(RequiredPositionContext), "IntakePosition").SetName("IntakePosition as not null");
        yield return new TestCaseData(typeof(NarrowBalanceContext), "LastStatementBalance").SetName("LastStatementBalance as decimal(18,2)");
        yield return new TestCaseData(typeof(NoServingLimitContext), "ServingLimit").SetName("A model that leaves ServingLimit out");
        yield return new TestCaseData(typeof(AccountNumberKeyContext), "AccountNumber").SetName("A key on AccountNumber");
    }

    [TestCaseSource(nameof(OneColumnWrong))]
    public async Task A_column_that_differs_is_a_failure_that_names_the_context_the_table_and_the_column(Type context, string column)
    {
        var failures = await Check([new ContextUnderTest(context, Channels)]);

        Assert.That(failures, Is.Not.Empty);
        Assert.That(failures, All(failure => failure.Context == context.FullName && failure.Table == "channels.Feed"));
        Assert.That(failures, Some(failure => failure.Column == column));
    }

    /// <summary>PE4 R3: a tax rate has two decimal places, and the annual rate of a tier four.</summary>
    [Test]
    public async Task A_tax_rate_that_is_mapped_with_four_decimal_places_is_a_failure_that_names_the_column()
    {
        var failures = await Check([new ContextUnderTest(typeof(TaxRateAsAnAnnualRateContext), "Core.Interest")]);

        Assert.That(failures, Is.Not.Empty);
        Assert.That(failures, All(failure => failure.Table == "core.Withholding" && failure.Column == "Rate"));
    }

    [Test]
    public async Task A_table_the_database_lacks_is_a_failure()
    {
        var failures = await Check(Made<NothingTableContext>());

        Assert.That(failures, Some(failure => failure.Table == "channels.Nothing" && failure.Column == null));
    }

    [Test]
    public async Task An_amount_marked_onto_a_bigint_column_is_a_failure_that_names_ADR_0004_point_12()
    {
        var failures = await Check(Made<AmountOnSequenceContext>());

        Assert.That(failures, Some(failure => failure.Column == "LastSequenceNumber" && failure.AdrPoint == "ADR 0004 point 12"));
    }

    [Test]
    public async Task An_unrounded_amount_marked_onto_a_column_of_money_is_a_failure_that_names_ADR_0004_point_19()
    {
        var failures = await Check(Made<UnroundedOnBalanceContext>());

        Assert.That(failures, Some(failure => failure.Column == "LastStatementBalance" && failure.AdrPoint == "ADR 0004 point 19"));
    }

    [Test]
    public async Task A_currency_marked_onto_an_nvarchar_column_is_a_failure_that_names_ADR_0004_point_12()
    {
        var failures = await Check(Made<CurrencyOnAccountNumberContext>());

        Assert.That(failures, Some(failure => failure.Column == "AccountNumber" && failure.AdrPoint == "ADR 0004 point 12"));
    }

    [Test]
    public async Task A_table_another_project_owns_is_a_failure_that_names_the_table_and_both_projects()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mybank-model-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var file in Directory.GetFiles(RepositoryRoot.SchemaFolder))
            {
                var text = File.ReadAllText(file).Replace("-- owner: Channels", "-- owner: Payments", StringComparison.Ordinal);
                File.WriteAllText(Path.Combine(folder, Path.GetFileName(file)), text);
            }

            var database = await TestRun.SharedDatabase();
            var failures = await ModelCheck.Run([new ContextUnderTest(typeof(ChannelsDbContext), Channels)], database.Owner, folder);

            Assert.That(failures, Some(failure =>
                failure.Table == "channels.Feed" && failure.Column == null &&
                failure.Found.Contains("Payments", StringComparison.Ordinal) && failure.Found.Contains(Channels, StringComparison.Ordinal)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task A_context_the_test_cannot_make_is_a_failure()
    {
        var failures = await Check(Made<NoUsableConstructorContext>());

        Assert.That(failures, Some(failure => failure.Context == typeof(NoUsableConstructorContext).FullName));
    }

    private static NUnit.Framework.Constraints.Constraint Some(Func<ModelFailure, bool> found) =>
        Has.Some.Matches<ModelFailure>(failure => failure is not null && found(failure));

    private static NUnit.Framework.Constraints.Constraint All(Func<ModelFailure, bool> found) =>
        Has.All.Matches<ModelFailure>(failure => failure is not null && found(failure));

    private static ContextUnderTest[] Made<TContext>() => [new(typeof(TContext), Channels)];

    private static async Task<IReadOnlyList<ModelFailure>> Check(IEnumerable<ContextUnderTest> contexts)
    {
        var database = await TestRun.SharedDatabase();
        return await ModelCheck.Run(contexts, database.Owner, RepositoryRoot.SchemaFolder);
    }
}
