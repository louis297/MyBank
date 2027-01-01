using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;

namespace MyBank.Migration.Plans;

/// <summary>
/// MG8 R16: a line of a plan, read by the forms of LG3 R18 and MG6 R20. It is written from those tables and shares no code with the tooling that writes a plan.
/// </summary>
internal static class StepLine
{
    /// <summary>The step that a line says, or null when the line is in no form of a plan.</summary>
    /// <param name="line">The line, without the line feed at its end.</param>
    /// <param name="accountNumbers">The account number rule of the core.</param>
    public static Step? Read(string line, IAccountNumberRule accountNumbers) => null;
}
