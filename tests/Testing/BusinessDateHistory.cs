namespace MyBank.Testing;

/// <summary>
/// The check of the history of the business date (CL1 R31), written once. A test runs it on a database after its own assertions.
/// </summary>
public static class BusinessDateHistory
{
    /// <summary>
    /// What is wrong with the history, each as one line that names a date, or nothing. It is whole when its dates run from the
    /// first business date with no gap; when every date before the latest was opened, was closing and was closed, and the latest
    /// was opened and not closed; and when each date was closed at the instant at which the next was opened.
    /// </summary>
    public static Task<IReadOnlyList<string>> Problems(TestDatabase database) => throw new NotImplementedException();
}
