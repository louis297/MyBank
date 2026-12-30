namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R7 and R11: a request that Fineract refused or did not answer as it should, or reads that do not agree. Each stops
/// the extract. The message is for a person: it names the request, and never holds a body that Fineract sent.
/// </summary>
internal sealed class ReadStopped(string message) : Exception(message)
{
    /// <summary>R11: something wrote to Fineract while the extract read it.</summary>
    public static ReadStopped WrittenWhileRead(string what) => new(
        $"Fineract was written to while it was read: {what}. An extract is made when nothing else writes to Fineract.");
}
