using MyBank.Platform.Operator;

namespace MyBank.Payments;

/// <summary>
/// The operator routes of Payments (CH5 R24 and R25, ADR 0007 point 43): one public table, which bank-api hands to the
/// operator frame beside that of Channels. Payments maps none of them itself.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } = [];
}
