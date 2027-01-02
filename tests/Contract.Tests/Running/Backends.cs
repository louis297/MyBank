using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>
/// The backends that exist, each with its test backend and the states that it can be put into. The contract tests that call the bank run once for each (CH1
/// R29, CH3 R36), and those that need a state that not every backend has run for each that has it (MG1 R30).
/// </summary>
public static class Backends
{
    private static readonly Dictionary<string, (Func<TestDatabase, Task<ITestBackend>> Start, BackendStates States)> TestBackends = new()
    {
        ["fineract"] = (FineractTestBackend.Start, FineractTestBackend.States),
        ["newcore"] = (NewCoreTestBackend.Start, NewCoreTestBackend.States),
    };

    public static IEnumerable<string> All => TestBackends.Keys;

    public static IEnumerable<string> ThatGoOutOfReach => ThatHave(BackendStates.OutOfReach);

    public static IEnumerable<string> ThatLoseAnAnswer => ThatHave(BackendStates.AnswerLost);

    public static IEnumerable<string> ThatBlockCreditsAlone => ThatHave(BackendStates.BlockedForCreditsAlone);

    public static IEnumerable<string> ThatTakeALaterValueDate => ThatHave(BackendStates.LaterValueDate);

    public static IEnumerable<string> ThatCloseADate => ThatHave(BackendStates.DateIsClosing);

    /// <summary>The changes of backend that a bank goes through (CO2 R31): the backend that it leaves, and the one that it goes on with.</summary>
    public static IEnumerable<object[]> Changes => [["fineract", "newcore"]];

    /// <param name="backend">The name of the backend.</param>
    /// <param name="database">The database of its bank under test.</param>
    public static Task<ITestBackend> Start(string backend, TestDatabase database) => TestBackends[backend].Start(database);

    private static IEnumerable<string> ThatHave(BackendStates state) => TestBackends.Where(its => its.Value.States.HasFlag(state)).Select(its => its.Key);
}
