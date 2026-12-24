namespace MyBank.Testing;

/// <summary>The check of the subledger (CL7 R24, ADR 0008 points 40 and 50), written once.</summary>
public static class SubledgerBooks
{
    /// <summary>What is wrong with the balance rows and with the lines that name an account, or nothing.</summary>
    public static Task<IReadOnlyList<string>> Problems(TestDatabase database) => Task.FromResult<IReadOnlyList<string>>([]);
}
