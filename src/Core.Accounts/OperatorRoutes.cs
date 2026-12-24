using MyBank.Platform.Operator;

namespace MyBank.Core.Accounts;

/// <summary>
/// The operator routes of customers and accounts (CL2 R16, ADR 0007 point 43): one public table, which bank-api hands to the operator frame
/// beside that of the ledger. Core.Accounts maps none of them itself. Each POST has a request id, and is harmless to repeat by it.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } = [];
}
