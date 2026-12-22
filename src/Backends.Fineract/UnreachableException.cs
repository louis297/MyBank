namespace MyBank.Backends.Fineract;

/// <summary>
/// A request that ends its call with the answer "unreachable" (CH9 R24), or "try again later" for a booking (CH4 R32).
/// It never leaves the adapter. Its message is the
/// reason of the port: the request, the status and the error codes, and no query, header or text of Fineract's.
/// </summary>
internal sealed class UnreachableException(string reason, bool wasAnswered = true) : Exception(reason)
{
    /// <summary>
    /// Whether Fineract sent a response. Without one, a write may still have been booked, and the next call looks
    /// (CH4 R39).
    /// </summary>
    public bool WasAnswered { get; } = wasAnswered;
}
