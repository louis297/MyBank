using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Interest.States;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest;

/// <summary>
/// The operator routes of interest (PE2 R33, ADR 0007 point 43): one public table, which bank-api hands to the operator frame beside those of the other core
/// projects. Core.Interest maps none of them itself. No route makes an accrual or names the amount or the date of an interest payment.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } = [.. ReadRoutes.Table, .. PaymentRoutes.Table, .. ComparisonRoutes.Table, .. StateRoutes.Table];
}
