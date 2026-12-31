namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R22 to R24: the control totals of a batch. Each is one figure of the control report, digit for digit, under the bank's word
/// for it. None is worked out here, and none is set against what was extracted.
/// </summary>
internal static class ControlTotals
{
    /// <summary>The member <c>controlTotals</c> of a control file.</summary>
    /// <exception cref="ControlReportRefused">The mapping has no row for something that a line names.</exception>
    public static JsonLine Of(ControlReport report) => throw new NotImplementedException();
}
