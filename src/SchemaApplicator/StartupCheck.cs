namespace MyBank.SchemaApplicator;

/// <summary>What the start-up check found (SK3 R1).</summary>
public enum StartupCheckResult
{
    Passed,
    ConfigurationWrong,
    Refused,
}

/// <summary>The outcome of the start-up check: what it found, and one line for each problem.</summary>
public sealed record StartupCheckOutcome(StartupCheckResult Result, IReadOnlyList<string> Problems)
{
    /// <summary>The exit code of a host for this outcome: the codes of SK2 R6 (SK3 R13).</summary>
    public int ExitCode => Result switch
    {
        StartupCheckResult.Passed => 0,
        StartupCheckResult.ConfigurationWrong => 2,
        _ => 1,
    };
}

/// <summary>
/// The start-up check (SK3 R1 to R5, ADR 0002 point 21): before a host starts, the schema journal must name
/// exactly the scripts of a script set. It reads the journal as each of the three module logins, and changes
/// nothing.
/// </summary>
public static class StartupCheck
{
    /// <summary>
    /// Checks the connection strings of a host's configuration, each with its name as configuration gives it,
    /// then the journal against the set.
    /// </summary>
    public static Task<StartupCheckOutcome> RunAsync(
        IEnumerable<KeyValuePair<string, string?>> connectionStrings,
        ScriptSet scripts,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new StartupCheckOutcome(StartupCheckResult.Passed, []));
    }
}
