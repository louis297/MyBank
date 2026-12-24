using System.Text.Json;
using System.Text.RegularExpressions;

namespace MyBank.Platform.Operator;

/// <summary>The JSON type of a field of an operator route's body (CH2 R58).</summary>
public enum OperatorFieldType
{
    String,
    WholeNumber,
    TrueOrFalse,
    Object,

    /// <summary>A JSON array (CL3 R2). The frame looks at nothing that is in it: the route reads each item.</summary>
    List,
}

/// <summary>A field of an operator route's body (CH2 R58): its name, a word in lowerCamelCase, whether it must be there, and its JSON type.</summary>
public sealed partial record OperatorField
{
    public OperatorField(string name, bool required, OperatorFieldType type)
    {
        if (!LowerCamelCase().IsMatch(name))
        {
            throw new ArgumentException($"The name of a field is a word in lowerCamelCase, not '{name}'.", nameof(name));
        }

        Name = name;
        Required = required;
        Type = type;
    }

    public string Name { get; }

    public bool Required { get; }

    public OperatorFieldType Type { get; }

    [GeneratedRegex("^[a-z][A-Za-z0-9]*$")]
    internal static partial Regex LowerCamelCase();
}

/// <summary>
/// What an operator route is given: the operator's name, the fields of the body, the values of the path's parameters,
/// and the services of the host, through which it reaches its module's use case.
/// </summary>
public sealed record OperatorRequest(
    string OperatorName,
    IReadOnlyDictionary<string, JsonElement> Fields,
    IReadOnlyDictionary<string, string> Values,
    IServiceProvider Services);

/// <summary>What an operator route gives back (CH2 R61): a result, invalidRequest with a detail, "request id reused", or "try again later".</summary>
public abstract record OperatorAnswer
{
    private OperatorAnswer()
    {
    }

    /// <summary>A result, written with the status 200 as JSON.</summary>
    public sealed record Result(object Body) : OperatorAnswer;

    /// <summary>A value outside its form: <c>400</c>, <c>invalidRequest</c>, with the detail.</summary>
    public sealed record Invalid(string Detail) : OperatorAnswer;

    /// <summary>The request id was used with other content (CH5 R24): <c>409</c>, <c>requestIdReused</c>, with no detail.</summary>
    public sealed record RequestIdReused : OperatorAnswer;

    /// <summary>The use case gave "try again later" (R9): <c>503</c>, <c>unavailable</c>.</summary>
    public sealed record TryAgainLater : OperatorAnswer;
}

/// <summary>
/// An operator route (CH2 R61, ADR 0007 points 7 to 9 and 43): its method, <c>GET</c> or <c>POST</c>; its path, under
/// <c>/operator/</c>; the fields of its body; and what answers it. A module gives its routes in one public table, and
/// maps none itself.
/// </summary>
public sealed record OperatorRoute
{
    public OperatorRoute(string method, string path, IReadOnlyList<OperatorField> fields, Func<OperatorRequest, CancellationToken, Task<OperatorAnswer>> answer)
    {
        if (method is not ("GET" or "POST"))
        {
            throw new ArgumentException($"An operator route's method is GET or POST, not '{method}'.", nameof(method));
        }

        if (!path.StartsWith("/operator/", StringComparison.Ordinal))
        {
            throw new ArgumentException($"An operator route's path begins with /operator/, not '{path}'.", nameof(path));
        }

        Method = method;
        Path = path;
        Fields = fields;
        Answer = answer;
    }

    public string Method { get; }

    public string Path { get; }

    public IReadOnlyList<OperatorField> Fields { get; }

    public Func<OperatorRequest, CancellationToken, Task<OperatorAnswer>> Answer { get; }
}
