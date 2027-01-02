using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Migration.Forwarding;
using MyBank.Migration.Loading;
using MyBank.Testing;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// What the tests of the two verbs of the bank's side share (MG5 R36): a core of the test's own, the environment variables, and the command. After each test the
/// books of the core hold.
/// </summary>
public abstract class LoadFixture : PackageFixture
{
    private TestDatabase? _database;

    protected TestDatabase Database => _database ?? throw new InvalidOperationException("The test made no core.");

    /// <summary>Closes the business date of the core by hand, as a run of EOD does at its beginning and at its end, and no step between them.</summary>
    protected BusinessDateClosing Closing => new(
        LedgerStore.Transactions(Database.Core), new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System, NullLogger<BusinessDateClosing>.Instance);

    /// <summary>The environment variables that the command is given. A test changes them before it runs it.</summary>
    protected Dictionary<string, string?> Variables { get; } = VariablesFor(core: null);

    /// <summary>The variables for a core that <see cref="CoreToLoad"/> made, or for none.</summary>
    protected static Dictionary<string, string?> VariablesFor(TestDatabase? core)
    {
        var variables = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Bank__TimeZone"] = "Pacific/Auckland",
            ["Migration__TransitAccounts__NZD"] = "1090-NZD",
            ["Migration__TransitAccounts__USD"] = "1090-USD",
            ["PATH"] = "/usr/bin",
        };
        if (core is not null)
        {
            variables["ConnectionStrings__Core"] = core.Core;
        }

        return variables;
    }

    /// <summary>The file of the reconciliation report, unless a test names another.</summary>
    protected string Report => Path.Combine(Place, "report.txt");

    /// <summary>How <c>forward</c> asks the core, and how it waits.</summary>
    private protected ForwardSetup Forwarding { get; set; } = ForwardSetup.Usual;

    /// <summary>The clock that the command is handed.</summary>
    protected TimeProvider Time { get; set; } = TimeProvider.System;

    protected string Output { get; private set; } = string.Empty;

    protected string Error { get; private set; } = string.Empty;

    protected string[] OutputLines => Output.Split('\n')[..^1];

    protected string[] ErrorLines => Error.Split('\n')[..^1];

    /// <summary>Whether the test wrote rows past the code, which the checks after it would find.</summary>
    protected bool WroteWrongRows { get; set; }

    /// <summary>MG3 R34 and PE3 R30: the checks of the books, after the assertions of the test.</summary>
    [TearDown]
    public async Task TheBooksHold()
    {
        if (_database is not null)
        {
            await using var database = _database;
            if (!WroteWrongRows)
            {
                Assert.That(await ProblemsOf(database), Is.Empty);
            }
        }
    }

    private protected static async Task<IReadOnlyList<string>> ProblemsOf(TestDatabase database) =>
    [
        .. await BusinessDateHistory.Problems(database), .. await EodRuns.Problems(database), .. await LedgerBooks.Problems(database),
        .. await SubledgerBooks.Problems(database), .. await ProductBooks.Problems(database), .. await InterestBooks.Problems(database),
    ];

    /// <summary>Makes the core of the test, and names it in the environment variables.</summary>
    protected async Task Make(CoreToLoad? core = null)
    {
        _database = await (core ?? new CoreToLoad()).Make();
        Variables["ConnectionStrings__Core"] = _database.Core;
    }

    /// <summary>Runs the command, and gives its exit code.</summary>
    protected Task<int> Run(params string[] arguments) => Run(LoadSetup.Usual, arguments);

    private async Task<int> Run(LoadSetup load, params string[] arguments)
    {
        (var exit, Output, Error) = await Result(load, arguments);
        return exit;
    }

    /// <summary>Runs the command and gives what it did, for a test that runs two at once.</summary>
    private protected async Task<(int Exit, string Output, string Error)> Result(LoadSetup load, params string[] arguments)
    {
        await using var output = new StringWriter { NewLine = "\n" };
        await using var error = new StringWriter { NewLine = "\n" };
        var exit = await Command.Run(arguments, Variables, output, error, Time, load, Forwarding);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Writes a package, the small one unless the test gives another, and runs <c>load</c>.</summary>
    /// <param name="package">The package.</param>
    /// <param name="sizes">How much a page holds. None is as much as the core takes.</param>
    /// <param name="around">What the test puts around the core, to see or to stop a call.</param>
    private protected Task<int> Load(WrittenPackage? package = null, PageSizes? sizes = null, Func<ICoreOfALoad, ICoreOfALoad>? around = null)
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }

        return LoadAgain((package ?? SmallPackage.Write()).Write(Folder), sizes, around);
    }

    /// <summary>Runs <c>load</c> with a package that is there.</summary>
    private protected Task<int> LoadAgain(string folder, PageSizes? sizes = null, Func<ICoreOfALoad, ICoreOfALoad>? around = null) =>
        Run(new LoadSetup(sizes ?? PageSizes.Usual, around ?? (core => core)), "load", folder);

    /// <summary>Runs <c>reconcile</c> with the package that is there.</summary>
    protected Task<int> Reconcile(string? file = null) => Run("reconcile", Folder, file ?? Report);

    /// <summary>The first column of a query, as text, in the core of the test.</summary>
    protected Task<IReadOnlyList<string>> Rows(string query) => Rows(Database.Core, query);

    protected static async Task<IReadOnlyList<string>> Rows(string connectionString, string query)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return rows;
    }

    /// <summary>How many customers, accounts, postings and records of a batch the core holds.</summary>
    protected async Task<string> Counts() => (await Rows(
        "SELECT CONCAT((SELECT COUNT(*) FROM core.Customer), ' ', (SELECT COUNT(*) FROM core.Account), ' ', (SELECT COUNT(*) FROM core.Posting), ' ', (SELECT COUNT(*) FROM core.BatchBegun))")).Single();
}
