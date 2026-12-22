namespace MyBank.Backends.Fineract;

/// <summary>
/// A read that ends its call with the answer "unreachable" (CH9 R24). It never leaves the adapter. Its message is the
/// reason of the port: the read, the status and the error codes, and no query, header or text of Fineract's.
/// </summary>
internal sealed class UnreachableException(string reason) : Exception(reason);
