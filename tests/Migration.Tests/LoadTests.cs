using MyBank.Migration.Loading;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R13, R15 to R17, R20 and R21: a load of the small package, and what the core holds after it.</summary>
public sealed class LoadTests : LoadFixture
{
    [Test]
    public async Task The_small_package_is_loaded_and_the_verb_says_what_it_did()
    {
        await Make();

        Assert.That(await Load(), Is.Zero, Error);

        Assert.That(OutputLines, Is.EqualTo(new[]
        {
            $"package {WrittenPackage.NameOf(Folder)}", "batch 1", "as-at 2026-12-05", "business-date 2026-12-06",
            "batch begun", "customers 6 0", "tax-data 5 0", "accounts 10 0", "gl-balances 6 0", "batch ended",
            "transit NZD 1090-NZD 0", "transit USD 1090-USD 0",
        }));
        Assert.That(Error, Is.Empty);
    }

    /// <summary>The pages are those of the core, and not those of a test: 500 customers, and 500 accounts (MG3 R13, R24).</summary>
    [Test]
    public async Task A_bank_of_one_customer_and_one_account_more_than_a_page_holds_is_loaded_in_two_pages_each_and_is_reconciled()
    {
        await Make();
        Calls? calls = null;

        Assert.That(await Load(LargePackage.Write("2026-12-05", customers: 501, accounts: 501, unused: 100, withAHold: 50), around: core => calls = new Calls(core)), Is.Zero, Error);

        Assert.That((calls!.Times["customers"].Calls, calls.Times["accounts"].Calls), Is.EqualTo((2, 2)));
        Assert.That(
            calls.Asked.Where(asked => asked.StartsWith("customers ", StringComparison.Ordinal) || asked.StartsWith("accounts ", StringComparison.Ordinal)).Select(asked => asked.Split(' ').Length - 1),
            Is.EqualTo(new[] { 500, 1, 500, 1 }));
        Assert.That(OutputLines, Has.Member("customers 501 0").And.Member("tax-data 501 0").And.Member("accounts 501 0"));
        Assert.That(await Rows("SELECT COUNT(*) FROM core.Posting WHERE PostingReference LIKE 'OPN-000001-I-%'"), Is.EqualTo(new[] { "2" }), "one posting of interest for each page");
        Assert.That(await Reconcile(), Is.Zero, Error);
    }

    [Test]
    public async Task The_core_then_holds_what_the_package_says()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);

        var books = await Books.Of(Database.Core);

        Assert.That(Of(books, "customer"), Is.EqualTo(new[]
        {
            "customer | C000001 | person | David White | 2026-12-06 | migration-load | TKO-C-C000001 | 1",
            "customer | C000002 | person | Mary Brown | 2026-12-06 | migration-load | TKO-C-C000002 | 1",
            "customer | C000003 | person | Zoë O'Neil | 2026-12-06 | migration-load | TKO-C-C000003 | 1",
            "customer | C000004 | organisation | Demo Corporate 1 Limited | 2026-12-06 | migration-load | TKO-C-C000004 | 1",
            "customer | C000005 | organisation | Demo Trust | 2026-12-06 | migration-load | TKO-C-C000005 | 1",
            "customer | C000006 | person | John Smith | 2026-12-06 | migration-load | TKO-C-C000006 | 1",
        }));
        Assert.That(Of(books, "tax-data"), Is.EqualTo(new[]
        {
            "tax-data | C000001 | 1 | 2026-12-06 | 49091850 | 17.50 | 0 | 2026-12-06 | migration-load | TKO-T-C000001",
            "tax-data | C000002 | 1 | 2026-12-06 | 35901981 | none | 0 | 2026-12-06 | migration-load | TKO-T-C000002",
            "tax-data | C000003 | 1 | 2026-12-06 | 49098576 | 33.00 | 0 | 2026-12-06 | migration-load | TKO-T-C000003",
            "tax-data | C000004 | 1 | 2026-12-06 | 136410132 | 28.00 | 0 | 2026-12-06 | migration-load | TKO-T-C000004",
            "tax-data | C000005 | 1 | 2026-12-06 | 81492026 | none | 1 | 2026-12-06 | migration-load | TKO-T-C000005",
        }), "R16: and none for the customer whose record has none");
        Assert.That(Of(books, "account"), Has.Count.EqualTo(10));
        Assert.That(Of(books, "account").Take(3).Append(Of(books, "account")[3]), Is.EqualTo(new[]
        {
            "account | 99-0001-0000037-000 | C000001 | SNZD-OLD | NZD | 2026-12-06 | migration-load | 801.6900 | 35.5000 | open | 1 | 2026-11-10 | 1 | 2026-12-05 | 2026-11-01 | 2026-11-10 | 1.23456789 | 1.23456789 | 2026-12-05",
            "account | 99-0001-0000037-001 | C000001 | SUSD | USD | 2026-12-06 | migration-load | 500.0000 | 0.0000 | open | 1 | 2026-11-03 | 1 | 2026-12-05 | 2026-11-01 | 2026-11-03 | 0.12345678 | 0.12345678 | 2026-12-05",
            "account | 99-0001-0000045-000 | C000002 | SNZD-OLD | NZD | 2026-12-06 | migration-load | 250.0000 | 0.0000 | open | 1 | 2026-11-04 | 1 | 2026-12-05 | 2026-11-01 | 2026-11-04 | 0.00400000 | 0.00400000 | 2026-12-05",
            "account | 99-0001-0000045-001 | C000002 | SUSD | USD | 2026-12-06 | migration-load | 0.0000 | 0.0000 | open | 0 | 2026-11-01 | 1 | 2026-12-05 | 2026-11-01 | 2026-11-01 | 0.00000000 | 0.00000000 | 2026-12-05",
        }));
        Assert.That(Of(books, "hold"), Is.EqualTo(new[]
        {
            "hold | 99-0001-0000037-000 | 1 | 25.0000 | Taken on: hold of 2026-12-03 | 2026-12-06 | migration-load",
            "hold | 99-0001-0000037-000 | 2 | 10.5000 | Taken on: hold of 2026-12-04 | 2026-12-06 | migration-load",
            "hold | 99-0001-0000061-000 | 1 | 99.0000 | Taken on: hold of 2026-12-05 | 2026-12-06 | migration-load",
            "hold | 99-0001-0000061-003 | 1 | 1.2500 | Taken on: hold of 2026-12-02 | 2026-12-06 | migration-load",
        }));
        Assert.That(Of(books, "freeze"), Is.EqualTo(new[]
        {
            "freeze | 99-0001-0000053-000 | debits | Taken on: block of 99-0001-0000053-000 | 2026-12-06 | migration-load",
            "freeze | 99-0001-0000053-001 | allActivity | Taken on: block of 99-0001-0000053-001 | 2026-12-06 | migration-load",
            "freeze | 99-0001-0000061-001 | allActivity | Taken on: block of 99-0001-0000061-001 | 2026-12-06 | migration-load",
        }));
        Assert.That(Of(books, "batch"), Is.EqualTo(new[] { $"batch | 1 | {WrittenPackage.NameOf(Folder)} | 2026-12-05 | 2026-12-06 | migration-load | 2026-12-06 | migration-load" }));
    }

    /// <summary>R17: and one posting of the kind accrual for each page of accounts, of which there is one.</summary>
    [Test]
    public async Task Each_balance_is_one_opening_posting_against_the_migration_transit_account_of_its_currency()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);

        var postings = Of(await Books.Of(Database.Core), "posting").Select(posting => posting.Replace("posting | ", string.Empty, StringComparison.Ordinal)).ToList();

        const string opening = "opening | 2026-12-06 | 2026-12-06 | migration-load | ";
        Assert.That(postings.Where(posting => posting.StartsWith("opening", StringComparison.Ordinal)), Is.EquivalentTo(new[]
        {
            opening + "debit 1090-NZD 801.6900 , credit 2010-NZD 801.6900 99-0001-0000037-000",
            opening + "debit 1090-USD 500.0000 , credit 2010-USD 500.0000 99-0001-0000037-001",
            opening + "debit 1090-NZD 250.0000 , credit 2010-NZD 250.0000 99-0001-0000045-000",
            opening + "debit 1090-NZD 1000.0000 , credit 2010-NZD 1000.0000 99-0001-0000053-000",
            opening + "debit 1090-USD 75.2500 , credit 2010-USD 75.2500 99-0001-0000053-001",
            opening + "debit 1090-NZD 120000.5000 , credit 2010-NZD 120000.5000 99-0001-0000061-000",
            opening + "debit 1090-USD 30000.0000 , credit 2010-USD 30000.0000 99-0001-0000061-001",
            opening + "debit 1090-NZD 42.4200 , credit 2010-NZD 42.4200 99-0001-0000061-002",
            opening + "debit 1090-USD 10.0000 , credit 2010-USD 10.0000 99-0001-0000061-003",
            opening + "debit 1010-NZD 122093.2900 , credit 1090-NZD 122093.2900 ",
            opening + "debit 1010-USD 30585.0000 , credit 1090-USD 30585.0000 ",
            opening + "debit 1090-NZD 0.4700 , credit 2030-NZD 0.4700 ",
            opening + "debit 1090-NZD 0.8700 , credit 2040-NZD 0.8700 ",
            opening + "debit 5010-NZD 2.6600 , credit 1090-NZD 2.6600 ",
            opening + "debit 5010-USD 0.2500 , credit 1090-USD 0.2500 ",
        }));
        Assert.That(postings.Count(posting => posting.StartsWith("accrual", StringComparison.Ordinal)), Is.EqualTo(1));
        Assert.That(postings, Has.Count.EqualTo(16));
    }

    [Test]
    public async Task With_pages_of_three_the_books_are_the_same_but_for_an_accrual_for_each_page()
    {
        await Make();
        Calls? calls = null;

        Assert.That(await Load(sizes: new PageSizes(3, 3, 5_000), around: core => calls = new Calls(core)), Is.Zero, Error);

        Assert.That(calls!.Asked, Is.EqualTo(new[]
        {
            "begin",
            "customers C000001 C000002 C000003", "tax-data C000001", "tax-data C000002", "tax-data C000003",
            "customers C000004 C000005 C000006", "tax-data C000004", "tax-data C000005",
            "accounts 99-0001-0000037-000 99-0001-0000037-001 99-0001-0000045-000",
            "accounts 99-0001-0000045-001 99-0001-0000053-000 99-0001-0000053-001",
            "accounts 99-0001-0000061-000 99-0001-0000061-001 99-0001-0000061-002",
            "accounts 99-0001-0000061-003",
            "gl-account 1010-NZD", "gl-account 1010-USD", "gl-account 2030-NZD", "gl-account 2040-NZD", "gl-account 5010-NZD", "gl-account 5010-USD",
            "end",
        }));
        var paged = await Books.Of(Database.Core);
        await using var whole = await new CoreToLoad().Make();
        Variables["ConnectionStrings__Core"] = whole.Core;
        Assert.That(await Load(), Is.Zero, Error);
        var books = await Books.Of(whole.Core);
        Assert.That(paged.Where(IsNoAccrual), Is.EqualTo(books.Where(IsNoAccrual)));
        Assert.That((paged.Count(line => !IsNoAccrual(line)), books.Count(line => !IsNoAccrual(line))), Is.EqualTo((4, 1)));

        static bool IsNoAccrual(string line) => !line.StartsWith("posting | accrual", StringComparison.Ordinal);
    }

    [Test]
    public async Task A_liability_with_a_balance_below_zero_is_debited()
    {
        await Make();
        var package = SmallPackage.Write();
        (package.GlBalance("2030-NZD")["balance"], package.GlBalance("1010-NZD")["balance"]) = ("-0.47", "122092.35");

        Assert.That(await Load(package), Is.Zero, Error);

        Assert.That(
            Of(await Books.Of(Database.Core), "posting").Where(posting => posting.Contains("2030-NZD", StringComparison.Ordinal)),
            Is.EqualTo(new[] { "posting | opening | 2026-12-06 | 2026-12-06 | migration-load | debit 2030-NZD 0.4700 , credit 1090-NZD 0.4700 " }));
    }

    /// <summary>R20: the package was taken on whole, and something is missing from it.</summary>
    [Test]
    public async Task A_package_that_does_not_balance_exits_with_3_and_nothing_is_posted_to_bring_it_to_zero()
    {
        await Make();
        var package = SmallPackage.Write();
        package.Records["gl-balances.jsonl"].Remove(package.GlBalance("1010-NZD"));

        Assert.That(await Load(package), Is.EqualTo(3), Error);

        Assert.That(OutputLines[^3..], Is.EqualTo(new[] { "batch ended", "transit NZD 1090-NZD 122093.29", "transit USD 1090-USD 0" }));
        Assert.That(Error, Is.Empty);
        Assert.That(Of(await Books.Of(Database.Core), "posting"), Has.Count.EqualTo(15));
    }

    /// <summary>R21: the core logs each taking on at the level Information, and a batch that is loaded again as a warning.</summary>
    [Test]
    public async Task No_line_holds_what_is_the_customers_and_only_a_warning_of_the_core_is_written()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        var said = Output;
        Assert.That(await Load(), Is.EqualTo(1));
        said += Output + Error;

        Assert.That(ErrorLines, Has.Some.StartsWith("Warning: Refused the batch 1").And.None.Contains("Took"));
        foreach (var held in new[] { "David", "Zoë", "Demo", "49091850", "Taken on:", "801.69", "120000.5" })
        {
            Assert.That(said, Does.Not.Contain(held));
        }
    }

    private static IReadOnlyList<string> Of(IEnumerable<string> books, string kind) => [.. books.Where(line => line.StartsWith($"{kind} | ", StringComparison.Ordinal))];
}
