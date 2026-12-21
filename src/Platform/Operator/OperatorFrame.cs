using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MyBank.Platform.Operator;

/// <summary>
/// The operator frame (CH2 R53, ADR 0007 point 42): every request to an operator path at the operator listener passes
/// through it. In order it checks the operator credential, looks for the route, reads the body of a POST, and calls
/// the route, and it stops at the first that answers.
/// </summary>
internal sealed class OperatorFrame(IReadOnlyList<OperatorRoute> routes, ILogger<OperatorFrame> logger)
{
    private readonly IReadOnlyList<OperatorRoute> _routes = routes;
    private readonly ILogger<OperatorFrame> _logger = logger;

    public Task Answer(HttpContext context) => throw new NotImplementedException();
}
