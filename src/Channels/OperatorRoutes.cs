using MyBank.Platform.Operator;

namespace MyBank.Channels;

/// <summary>
/// The operator routes of Channels (CH2 R61 and R62, ADR 0007 point 43): one public table, which bank-api hands to the
/// operator frame. Channels maps none of them itself.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } = [];
}
