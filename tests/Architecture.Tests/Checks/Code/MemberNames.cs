using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>How a failure writes a member: with its declaring type (SK4 R11).</summary>
public static class MemberNames
{
    /// <summary>
    /// A field or a property read as <c>Type.Name</c>; a generic method as <c>Type.Name&lt;Arguments&gt;</c>; any other
    /// method as <c>Type.Name(Parameters)</c>, and a conversion with <c>: Result</c> after it.
    /// </summary>
    public static string Display(MemberReference member)
    {
        var declaringType = TypeKinds.NameOf(member.DeclaringType);
        if (member is not MethodReference method)
        {
            return $"{declaringType}.{member.Name}";
        }

        if (method is GenericInstanceMethod generic)
        {
            var arguments = string.Join(", ", generic.GenericArguments.Select(TypeKinds.NameOf));
            return $"{declaringType}.{generic.ElementMethod.Name}<{arguments}>";
        }

        if (method.Name.StartsWith("get_", StringComparison.Ordinal) && method.Parameters.Count == 0)
        {
            return $"{declaringType}.{method.Name[4..]}";
        }

        var parameters = string.Join(", ", method.Parameters.Select(parameter => TypeKinds.NameOf(parameter.ParameterType)));
        var result = method.Name is "op_Explicit" or "op_Implicit" ? $": {TypeKinds.NameOf(method.ReturnType)}" : string.Empty;
        return $"{declaringType}.{method.Name}({parameters}){result}";
    }

    /// <summary>The full name of the type that declares a member, without the arguments of a generic type.</summary>
    public static string DeclaringTypeName(MemberReference member) => ElementName(member.DeclaringType);

    /// <summary>The full name of a type, without the arguments of a generic type.</summary>
    public static string ElementName(TypeReference type) =>
        TypeKinds.NameOf(type is GenericInstanceType generic ? generic.ElementType : type);
}
