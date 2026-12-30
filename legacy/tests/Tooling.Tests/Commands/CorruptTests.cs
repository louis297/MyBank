using System.Globalization;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// MG6 R27 to R29: the verb <c>corrupt</c>. The stand-in holds the migration bank up to 2026-12-05 and has the business
/// date 2026-12-06, and what Docker is handed is answered as <c>psql</c> would, with the balance then served as written.
/// </summary>
public sealed class CorruptTests : BookFixture
{
    private static readonly DateOnly Closed = new(2026, 12, 5);

    private static IReadOnlyList<ImpossibleState> States => ImpossibleState.Of(BankInput.Migration, Closed);

    /// <summary>What <c>psql</c> answers in place of the stand-in, for the statement with that number, counted from 1.</summary>
    private readonly Dictionary<int, DockerResult> _instead = [];

    private void HoldsTheMigrationBank()
    {
        Bank.Holds(PlansTo(BankInput.Migration, Closed));
        Bank.BusinessDate = Closed.AddDays(1);
        Docker.Respond = call => _instead.Remove(Docker.Calls.Count, out var instead) ? instead : Bank.Psql(call.Arguments[^1]);
    }

    /// <summary>The statement for a state, as the spec writes it.</summary>
    private static string Statement(ImpossibleState state) => state.Kind == DirtyKind.BelowZero
        ? $"UPDATE m_savings_account SET account_balance_derived = {state.Value.ToString("0.00", CultureInfo.InvariantCulture)} WHERE external_id = '{state.Account.Number}';"
        : $"UPDATE m_savings_account SET account_balance_derived = trunc(account_balance_derived, 2) + {state.Value.ToString("0.000", CultureInfo.InvariantCulture)} WHERE external_id = '{state.Account.Number}';";

    private IEnumerable<string> Statements => Docker.Calls.Select(call => call.Arguments[^1]);

    private FakeBank.Account Held(ImpossibleState state) => Bank.Accounts[state.Account.Number.ToString()];

    [Test]
    public async Task Each_state_is_one_statement_after_one_read_of_its_account_and_the_balance_is_then_served_as_written()
    {
        HoldsTheMigrationBank();

        var exit = await Run("corrupt", "migration");

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(States, Is.Not.Empty);
        Assert.That(Statements, Is.EqualTo(States.Select(Statement)));
        Assert.That(
            Docker.Calls.Select(call => call.Arguments.Skip(3).SkipLast(1)),
            Has.All.EqualTo(new[] { "exec", "-T", "db", "psql", "-U", "fineract", "-d", "fineract_default", "-v", "ON_ERROR_STOP=1", "-c" }));
        Assert.That(Bank.Requests.TakeLast(States.Count), Is.EqualTo(States.Select(state => $"GET /savingsaccounts/external-id/{state.Account.Number}")));
        Assert.That(WriteRequests, Is.Empty);
        Assert.That(OutputLines, Has.Length.EqualTo(States.Count));
        foreach (var (state, line) in States.Zip(OutputLines))
        {
            Assert.That(line, Does.Contain(state.Account.Number.ToString()).And.Contain(state.Kind == DirtyKind.BelowZero ? "below-zero" : "fraction"));
            Assert.That(Held(state).WrittenBalance, state.Kind == DirtyKind.BelowZero ? Is.EqualTo(state.Value) : Is.EqualTo(Held(state).Balance + state.Value));
        }
    }

    [Test]
    public async Task A_second_corrupt_hands_Docker_nothing_and_says_that_nothing_was_changed()
    {
        HoldsTheMigrationBank();
        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Done), Error.ToString());
        Docker.Forget();

        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(OutputLines[^1], Is.EqualTo("Nothing was changed."));
        Assert.That(OutputLines, Has.Length.EqualTo(States.Count + 1));
    }

    [Test]
    public async Task A_balance_that_Fineract_worked_out_again_is_the_one_that_is_written()
    {
        HoldsTheMigrationBank();
        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Done), Error.ToString());
        Docker.Forget();
        var state = States[^1];
        Bank.AddTransaction(Held(state), FakeBank.Deposit, 1.00m, Closed.AddDays(1), "of the test");

        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Done), Error.ToString());

        Assert.That(Statements, Is.EqualTo(new[] { Statement(state) }));
    }

    [Test]
    public async Task A_statement_that_changes_no_row_stops_corrupt_and_the_next_run_goes_on()
    {
        HoldsTheMigrationBank();
        _instead[2] = FakeDocker.Gives("UPDATE 0\n");

        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Failed));

        Assert.That(Error.ToString(), Does.Contain(States[1].Account.Number.ToString()).And.Contain("UPDATE 0"));
        Assert.That(Docker.Calls, Has.Count.EqualTo(2));
        Docker.Forget();

        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Statements, Is.EqualTo(States.Skip(1).Select(Statement)));
    }

    [Test]
    public async Task A_failure_of_Docker_stops_corrupt_and_names_the_account()
    {
        HoldsTheMigrationBank();
        _instead[1] = FakeDocker.Fails("no such service: db");

        Assert.That(await Run("corrupt", "migration"), Is.EqualTo(Command.Failed));

        Assert.That(Error.ToString(), Does.Contain(States[0].Account.Number.ToString()).And.Contain("no such service: db"));
        Assert.That(Docker.Calls, Has.Count.EqualTo(1));
    }

    private async Task Refused(string[] words, params string[] named)
    {
        Assert.That(await Run(["corrupt", .. words]), Is.EqualTo(Command.Failed));

        foreach (var name in named)
        {
            Assert.That(Error.ToString(), Does.Contain(name));
        }

        Assert.That(Docker.Calls, Is.Empty);
        Assert.That(WriteRequests, Is.Empty);
        Assert.That(Output.ToString(), Is.Empty);
    }

    [Test]
    public async Task With_no_word_it_is_refused_because_the_default_bank_has_no_dirty_data()
    {
        HoldsTheMigrationBank();

        await Refused([], "dirty data");
    }

    [Test]
    public async Task A_Fineract_with_no_business_date_is_refused()
    {
        HoldsTheMigrationBank();
        Bank.BusinessDate = null;

        await Refused(["migration"], "business date");
    }

    [Test]
    public async Task A_Fineract_whose_closed_date_is_before_the_first_business_date_is_refused()
    {
        HoldsTheMigrationBank();
        Bank.BusinessDate = First;

        await Refused(["migration"], "2026-10-31", "2026-11-01");
    }

    [Test]
    public async Task A_Fineract_that_holds_another_bank_is_refused()
    {
        Bank.Holds(PlansTo(Closed));
        Bank.BusinessDate = Closed.AddDays(1);

        await Refused(["migration"], "2026-12-05");
    }

    [Test]
    public async Task Corrupt_extra_exits_with_2_and_the_usage_names_corrupt()
    {
        Assert.That(await Run("corrupt", "extra"), Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain("corrupt [words]"));
        Assert.That(Network.Sent, Is.Empty);
        Assert.That(Docker.Calls, Is.Empty);
    }
}
