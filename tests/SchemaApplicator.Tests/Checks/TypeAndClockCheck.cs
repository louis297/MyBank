using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// SK2 R37 and R38: no script names a date-and-time type without an offset or a binary floating point or money
/// type, and none reads the server's clock, wherever it stands. The lists are kept here, with the test.
/// </summary>
public static class TypeAndClockCheck
{
    private static readonly Dictionary<SqlDataTypeOption, (string Name, string Point)> ForbiddenTypes = new()
    {
        [SqlDataTypeOption.DateTime] = ("datetime", Points.Adr0003(8)),
        [SqlDataTypeOption.DateTime2] = ("datetime2", Points.Adr0003(8)),
        [SqlDataTypeOption.SmallDateTime] = ("smalldatetime", Points.Adr0003(8)),
        [SqlDataTypeOption.Float] = ("float", Points.Adr0004(14)),
        [SqlDataTypeOption.Real] = ("real", Points.Adr0004(14)),
        [SqlDataTypeOption.Money] = ("money", Points.Adr0004(14)),
        [SqlDataTypeOption.SmallMoney] = ("smallmoney", Points.Adr0004(14)),
    };

    /// <summary>The functions that read the server's clock (ADR 0003 point 9).</summary>
    private static readonly HashSet<string> ClockFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "GETDATE", "GETUTCDATE", "SYSDATETIME", "SYSUTCDATETIME", "SYSDATETIMEOFFSET",
    };

    public static IEnumerable<ScriptFailure> Run(ParsedScript script)
    {
        var visitor = new Visitor(script.File);
        script.Tree!.Accept(visitor);
        return visitor.Failures;
    }

    private sealed class Visitor(string file) : TSqlFragmentVisitor
    {
        public List<ScriptFailure> Failures { get; } = [];

        public override void Visit(SqlDataTypeReference node)
        {
            if (ForbiddenTypes.TryGetValue(node.SqlDataTypeOption, out var forbidden))
            {
                Failures.Add(new ScriptFailure(file, node.StartLine, $"the type {forbidden.Name}", forbidden.Point));
            }
        }

        public override void Visit(FunctionCall node)
        {
            if (node.CallTarget is null && ClockFunctions.Contains(node.FunctionName.Value))
            {
                Clock(node.FunctionName.Value.ToUpperInvariant(), node.StartLine);
            }
        }

        public override void Visit(ParameterlessCall node)
        {
            switch (node.ParameterlessCallType)
            {
                case ParameterlessCallType.CurrentTimestamp:
                    Clock("CURRENT_TIMESTAMP", node.StartLine);
                    break;
                case ParameterlessCallType.CurrentDate:
                    Clock("CURRENT_DATE", node.StartLine);
                    break;
            }
        }

        private void Clock(string name, int line) =>
            Failures.Add(new ScriptFailure(file, line, $"{name}, which reads the server's clock", Points.Adr0003(9)));
    }
}
