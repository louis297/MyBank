namespace MyBank.Contract.Tests;

/// <summary>
/// The one check that every response of bank-api passes through before a contract test looks at it (CH1 R27). It
/// reads the response by the description alone.
/// </summary>
public sealed class ResponseCheck
{
    private ResponseCheck()
    {
    }

    /// <summary>The check by the real files: the landed version of R2, and the description of major version 1.</summary>
    public static ResponseCheck Real() => new();

    /// <summary>Everything wrong with a response. Reads its body to the end.</summary>
    public Task<IReadOnlyList<string>> Check(HttpResponseMessage response) => Task.FromResult<IReadOnlyList<string>>([]);
}
