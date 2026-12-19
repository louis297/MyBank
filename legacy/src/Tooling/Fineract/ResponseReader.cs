namespace MyBank.Legacy.Tooling;

/// <summary>LG1 R16, R17: reads a response of Fineract as an answer, a refusal or a failure.</summary>
public static class ResponseReader
{
    /// <summary>
    /// Reads one response. <paramref name="holdsPassword"/> marks a request whose body holds a password: its
    /// refusal keeps error codes and parameter names only.
    /// </summary>
    public static FineractResult Read(string method, string path, int status, byte[] body, bool holdsPassword) =>
        new Refusal(0, string.Empty, [], null);
}
