using MyBank.Platform.Operator;

namespace MyBank.Core.Eod;

/// <summary>
/// The operator routes of Core.Eod (PE3 R26, ADR 0007 point 43): one public table, which bank-api hands to the operator frame beside those of the
/// other core projects. It has the read of a run and nothing else: no route starts a run, runs a step, passes over one, or writes the record.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } = [];
}
