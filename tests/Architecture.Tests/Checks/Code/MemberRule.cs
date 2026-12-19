using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// A member refused by a table of SK4, matched by what it is and not by how the source wrote it (SK4 R9): the type
/// that declares it, its name and, where the table says so, the types it takes or gives back. A property is matched
/// by a read of it.
/// </summary>
public sealed class MemberRule
{
    private readonly List<Func<MethodReference, bool>> _conditions = [];

    private MemberRule(string type, string name)
    {
        Type = type;
        Name = name;
    }

    /// <summary>The full name of the declaring type; a generic type with its arity (System.Threading.Tasks.Task`1).</summary>
    public string Type { get; }

    /// <summary>The member's name in metadata.</summary>
    public string Name { get; }

    public static MemberRule Method(string type, string name) => new(type, name);

    public static IEnumerable<MemberRule> Methods(string type, params string[] names) =>
        names.Select(name => new MemberRule(type, name));

    /// <summary>A read of a property: a call of its getter.</summary>
    public static MemberRule Property(string type, string name) => new(type, "get_" + name);

    public static MemberRule Constructor(string type) => new(type, ".ctor");

    public static MemberRule ExplicitConversion(string type) => new(type, "op_Explicit");

    public static MemberRule ImplicitConversion(string type) => new(type, "op_Implicit");

    /// <summary>Only the overload that takes exactly these types, in this order.</summary>
    public MemberRule WithParameters(params string[] types) => When(method =>
        method.Parameters.Select(parameter => parameter.ParameterType.FullName).SequenceEqual(types, StringComparer.Ordinal));

    /// <summary>Only an overload that takes at least one of these types.</summary>
    public MemberRule TakingAnyOf(params string[] types) => When(method =>
        method.Parameters.Any(parameter => types.Contains(parameter.ParameterType.FullName, StringComparer.Ordinal)));

    /// <summary>Only an overload that takes none of these types.</summary>
    public MemberRule NotTaking(params string[] types) => When(method =>
        !method.Parameters.Any(parameter => types.Contains(parameter.ParameterType.FullName, StringComparer.Ordinal)));

    /// <summary>Only an overload that gives back one of these types.</summary>
    public MemberRule Returning(params string[] types) => When(method =>
        types.Contains(method.ReturnType.FullName, StringComparer.Ordinal));

    /// <summary>Only a generic method given one of these types as its type argument.</summary>
    public MemberRule WithTypeArgument(params string[] types) => When(method =>
        method is GenericInstanceMethod generic
        && generic.GenericArguments.Any(argument => types.Contains(argument.FullName, StringComparer.Ordinal)));

    public bool Matches(MemberReference member) =>
        member is MethodReference method
        && string.Equals(ElementName(method), Name, StringComparison.Ordinal)
        && string.Equals(MemberNames.DeclaringTypeName(method), Type, StringComparison.Ordinal)
        && _conditions.All(condition => condition(method));

    private static string ElementName(MethodReference method) =>
        method is GenericInstanceMethod generic ? generic.ElementMethod.Name : method.Name;

    private MemberRule When(Func<MethodReference, bool> condition)
    {
        _conditions.Add(condition);
        return this;
    }
}
