namespace MyBank.Legacy.Tooling.Tests;

/// <summary>MG6 R3 to R5: the input words, by which a command is told which bank it plans, books or rebuilds.</summary>
public sealed class InputWordsTests : BookFixture
{
    private static readonly BankInput Fifty = BankInput.Create(2, First, 50)!;

    private static IEnumerable<TestCaseData> Words =>
    [
        new TestCaseData(Array.Empty<string>(), BankInput.Default).SetArgDisplayNames("no word"),
        new TestCaseData(new[] { "migration" }, BankInput.Migration).SetArgDisplayNames("migration"),
        new TestCaseData(new[] { "seed=2", "customers=50" }, Fifty).SetArgDisplayNames("seed=2 customers=50"),
        new TestCaseData(new[] { "customers=50", "dirty=no", "first=2026-11-01", "seed=2" }, Fifty).SetArgDisplayNames("four words"),
        new TestCaseData(new[] { "customers=300", "dirty=yes" }, BankInput.Migration).SetArgDisplayNames("customers=300 dirty=yes"),
    ];

    [TestCaseSource(nameof(Words))]
    public async Task Plan_writes_the_plan_of_the_bank_it_is_told(string[] words, BankInput told)
    {
        var exit = await Run(["plan", "2026-11-01", .. words]);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Output.ToString() == Generator.PlanOf(told, First).Text, Is.True);
    }

    [TestCaseSource(nameof(Words))]
    public async Task Book_books_the_bank_it_is_told(string[] words, BankInput told)
    {
        var exit = await Book(words);

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(OutputLines, Is.EqualTo(Generator.PlanOf(told, First).Steps.Select(step => step.Line)));
    }

    [Test]
    public void The_migration_bank_opens_300_ordinary_customers_on_its_first_business_date() =>
        Assert.That(Generator.PlanOf(BankInput.Migration, First).Steps.Count(step => step.Kind == StepKind.OpenCustomer && step.Customer!.Kind == CustomerKind.Person), Is.EqualTo(300));

    [TestCase("book seed=1 seed=2", "seed")]
    [TestCase("book size=5", "size=5")]
    [TestCase("book migration dirty=no", "migration")]
    [TestCase("book seed=1 migration", "migration")]
    [TestCase("book migration migration", "migration")]
    [TestCase("book customers=0", "customers")]
    [TestCase("book customers=20001", "customers")]
    [TestCase("book customers=99999999999", "customers=99999999999")]
    [TestCase("book seed=-1", "seed=-1")]
    [TestCase("book seed=", "seed=")]
    [TestCase("book dirty=maybe", "dirty=maybe")]
    [TestCase("book first=1/11/2026", "first=1/11/2026")]
    [TestCase("book first=2008-12-31", "2009-01-01")]
    [TestCase("book first=2010-12-31 dirty=yes", "2011-01-01")]
    [TestCase("book last=2026-12-05", "last=2026-12-05")]
    [TestCase("open last=2026-12-05", "last=2026-12-05")]
    [TestCase("plan 2026-11-01 last=2026-12-05", "last=2026-12-05")]
    [TestCase("plan 2026-10-31 migration", "2026-10-31")]
    [TestCase("plan 2026-11-01 first=2026-11-02", "2026-11-01")]
    [TestCase("advance 2026-11-01 migration", "migration")]
    [TestCase("report migration", "migration")]
    [TestCase("load migration", "migration")]
    [TestCase("start migration", "migration")]
    [TestCase("stop migration", "migration")]
    [TestCase("remove migration", "migration")]
    [TestCase("rebuild last=2026-10-31", "last=2026-10-31")]
    [TestCase("rebuild last=2027-12-06", "last=2027-12-06")]
    [TestCase("rebuild last=2026-11-10 last=2026-11-11", "last")]
    [TestCase("extend", "last=")]
    [TestCase("extend migration", "last=")]
    [TestCase("extend last=2026-12-08 last=2026-12-09", "last")]
    [TestCase("extend last=2026-10-31", "last=2026-10-31")]
    [TestCase("extend last=2027-12-06", "last=2027-12-06")]
    [TestCase("extend last=8/12/2026", "last=8/12/2026")]
    public async Task Wrong_words_exit_with_2_say_what_is_wrong_and_ask_nothing_of_Docker_and_of_Fineract(string arguments, string named)
    {
        var exit = await Run(arguments.Split(' '));

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain(named));
        Assert.That(Output.ToString(), Is.Empty);
        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(Network.Sent, Is.Empty);
    }

    [TestCase("rebuild migration last=2026-11-10")]
    [TestCase("rebuild last=2026-11-10 migration")]
    [TestCase("rebuild last=2027-12-05")]
    [TestCase("rebuild first=2026-10-01 last=2026-10-01")]
    public async Task Rebuild_takes_a_last_business_date_beside_the_words_of_a_bank(string arguments)
    {
        Docker.Respond = _ => FakeDocker.Fails("Made up for a test.");

        var exit = await Run(arguments.Split(' '));

        Assert.That(exit, Is.EqualTo(Command.Failed), Error.ToString());
        Assert.That(Docker.ComposeCalls, Is.EqualTo(new[] { "down --volumes" }));
    }

    [Test]
    public async Task The_usage_names_the_words()
    {
        await Run("book", "size=5");

        Assert.That(Error.ToString(), Does.Contain("seed=<n>").And.Contain("first=<yyyy-MM-dd>").And.Contain("customers=<n>").And.Contain("dirty=yes|no").And.Contain("migration").And.Contain("last=<yyyy-MM-dd>"));
    }

    /// <summary>R5: Fineract does not say which bank it holds, and the look at the date before finds that it is another.</summary>
    [Test]
    public async Task Book_told_another_bank_than_Fineract_holds_names_the_date_before_and_writes_nothing()
    {
        Bank.Holds(PlansTo(BankInput.Migration, new DateOnly(2026, 11, 5)));
        Bank.BusinessDate = new DateOnly(2026, 11, 6);

        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("2026-11-05"));
        Assert.That(Bank.Writes, Is.Empty);

        Assert.That(await Book("migration"), Is.EqualTo(Command.Done), Error.ToString());
    }

    [Test]
    public async Task Advance_takes_a_date_from_2009_on()
    {
        var exit = await Run("advance", "2009-01-01");

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("Fineract's business date is 2026-11-01, not 2009-01-01"));
    }
}
