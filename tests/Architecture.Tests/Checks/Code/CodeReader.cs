using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MyBank.Architecture.Tests;

/// <summary>Where a thing was found: the source file, as a path from the root, and the line. Both are null outside a method body, or when there are no symbols.</summary>
public sealed record Place(string? Source, int? Line)
{
    public static Place None { get; } = new(null, null);
}

/// <summary>
/// A type named by the code of <paramref name="Owner"/> (SK4, "names a type"). <paramref name="AsDeclaringType"/>
/// is true when the type is named because it declares a member the code names.
/// </summary>
public sealed record TypeUse(TypeDefinition Owner, TypeReference Type, bool AsDeclaringType, Place Place);

/// <summary>A member named by a method body of <paramref name="Owner"/> (SK4, "names a member").</summary>
public sealed record MemberUse(TypeDefinition Owner, MemberReference Member, Place Place);

/// <summary>An assembly that the code of <paramref name="Owner"/> needs a check to read, and that cannot be found (SK4 R2).</summary>
public sealed record UnresolvedUse(TypeDefinition Owner, string Assembly);

/// <summary>A string the assembly holds as a constant, in the code of <paramref name="Owner"/> (SK4, "literal").</summary>
public sealed record LiteralUse(TypeDefinition Owner, string Text, Place Place);

/// <summary>
/// Everything the code of one assembly names, each thing given to the type whose code it is (SK4, "code of a
/// type"): code the compiler moved into a type of its own belongs to the type the source wrote it in.
/// </summary>
public sealed class ModuleCode
{
    private readonly string _root;

    private ModuleCode(ModuleDefinition module, string root)
    {
        Module = module;
        _root = root;
    }

    public ModuleDefinition Module { get; }

    public List<TypeUse> Types { get; } = [];

    public List<MemberUse> Members { get; } = [];

    public List<LiteralUse> Literals { get; } = [];

    public List<UnresolvedUse> Unresolved { get; } = [];

    /// <summary>Every type of the assembly that the source wrote: not one the compiler made.</summary>
    public IEnumerable<TypeDefinition> SourceTypes => Module.GetTypes().Where(type => !TypeKinds.IsCompilerWritten(type));

    public static ModuleCode Read(ModuleDefinition module, string root)
    {
        var code = new ModuleCode(module, root);
        foreach (var type in module.GetTypes())
        {
            code.ReadType(type);
        }

        // The attributes of the assembly and of its module are code of no type: they are given to the module's
        // own type, <Module>, which a failure names as the assembly.
        var moduleType = module.Types.First(TypeKinds.IsModuleType);
        code.ReadAttributes(moduleType, module.Assembly.CustomAttributes);
        code.ReadAttributes(moduleType, module.CustomAttributes);

        return code;
    }

    private void ReadType(TypeDefinition type)
    {
        var owner = TypeKinds.OwnerOf(type);

        NameType(owner, type.BaseType, Place.None);
        foreach (var implementation in type.Interfaces)
        {
            NameType(owner, implementation.InterfaceType, Place.None);
            ReadAttributes(owner, implementation.CustomAttributes);
        }

        ReadAttributes(owner, type.CustomAttributes);
        ReadGenericParameters(owner, type.GenericParameters);

        foreach (var field in type.Fields)
        {
            NameType(owner, field.FieldType, Place.None);
            ReadAttributes(owner, field.CustomAttributes);
            if (field.HasConstant && field.Constant is string text)
            {
                Literals.Add(new LiteralUse(owner, text, Place.None));
            }
        }

        foreach (var property in type.Properties)
        {
            NameType(owner, property.PropertyType, Place.None);
            ReadAttributes(owner, property.CustomAttributes);
            ReadParameters(owner, property.Parameters);
        }

        foreach (var @event in type.Events)
        {
            NameType(owner, @event.EventType, Place.None);
            ReadAttributes(owner, @event.CustomAttributes);
        }

        foreach (var method in type.Methods)
        {
            ReadMethod(owner, method);
        }
    }

    private void ReadMethod(TypeDefinition owner, MethodDefinition method)
    {
        NameType(owner, method.ReturnType, Place.None);
        ReadAttributes(owner, method.CustomAttributes);
        ReadAttributes(owner, method.MethodReturnType.CustomAttributes);
        ReadParameters(owner, method.Parameters);
        ReadGenericParameters(owner, method.GenericParameters);
        foreach (var overridden in method.Overrides)
        {
            NameType(owner, overridden.DeclaringType, Place.None, asDeclaringType: true);
        }

        if (!method.HasBody)
        {
            return;
        }

        var places = new Places(method, _root);
        var firstUse = new Dictionary<int, Place>();
        foreach (var instruction in method.Body.Instructions)
        {
            var place = places.Of(instruction);
            if (LocalIndex(instruction) is { } local)
            {
                firstUse.TryAdd(local, place);
            }

            switch (instruction.Operand)
            {
                case MethodReference member:
                    NameMember(owner, member, place);
                    break;
                case FieldReference member:
                    NameMember(owner, member, place);
                    break;
                case TypeReference named:
                    NameType(owner, named, place);
                    break;
                case string text when instruction.OpCode.Code == Code.Ldstr:
                    Literals.Add(new LiteralUse(owner, text, place));
                    break;
                case CallSite site:
                    NameType(owner, site.ReturnType, place);
                    ReadParameters(owner, site.Parameters, place);
                    break;
            }
        }

        foreach (var variable in method.Body.Variables)
        {
            NameType(owner, variable.VariableType, firstUse.GetValueOrDefault(variable.Index, Place.None));
        }

        foreach (var handler in method.Body.ExceptionHandlers.Where(handler => handler.CatchType is not null))
        {
            NameType(owner, handler.CatchType, places.Of(handler.HandlerStart));
        }
    }

    private void NameMember(TypeDefinition owner, MemberReference member, Place place)
    {
        Members.Add(new MemberUse(owner, member, place));
        NameType(owner, member.DeclaringType, place, asDeclaringType: true);
        if (member is GenericInstanceMethod generic)
        {
            foreach (var argument in generic.GenericArguments)
            {
                NameType(owner, argument, place);
            }
        }
    }

    /// <summary>Names a type and every type it is made of: its generic arguments, element type and modifiers.</summary>
    private void NameType(TypeDefinition owner, TypeReference? type, Place place, bool asDeclaringType = false)
    {
        switch (type)
        {
            case null:
            case GenericParameter:
                return;
            case GenericInstanceType generic:
                NameType(owner, generic.ElementType, place, asDeclaringType);
                foreach (var argument in generic.GenericArguments)
                {
                    NameType(owner, argument, place);
                }

                return;
            case RequiredModifierType required:
                NameType(owner, required.ModifierType, place);
                NameType(owner, required.ElementType, place, asDeclaringType);
                return;
            case OptionalModifierType optional:
                NameType(owner, optional.ModifierType, place);
                NameType(owner, optional.ElementType, place, asDeclaringType);
                return;
            case FunctionPointerType pointer:
                NameType(owner, pointer.ReturnType, place);
                ReadParameters(owner, pointer.Parameters, place);
                return;
            case TypeSpecification specification:
                NameType(owner, specification.ElementType, place, asDeclaringType);
                return;
            default:
                Types.Add(new TypeUse(owner, type, asDeclaringType, place));
                return;
        }
    }

    private void ReadParameters(TypeDefinition owner, IEnumerable<ParameterDefinition> parameters, Place? place = null)
    {
        foreach (var parameter in parameters)
        {
            NameType(owner, parameter.ParameterType, place ?? Place.None);
            ReadAttributes(owner, parameter.CustomAttributes);
        }
    }

    private void ReadGenericParameters(TypeDefinition owner, IEnumerable<GenericParameter> parameters)
    {
        foreach (var parameter in parameters)
        {
            ReadAttributes(owner, parameter.CustomAttributes);
            foreach (var constraint in parameter.Constraints)
            {
                NameType(owner, constraint.ConstraintType, Place.None);
                ReadAttributes(owner, constraint.CustomAttributes);
            }
        }
    }

    private void ReadAttributes(TypeDefinition owner, IEnumerable<CustomAttribute> attributes)
    {
        foreach (var attribute in attributes)
        {
            NameType(owner, attribute.AttributeType, Place.None);

            IEnumerable<CustomAttributeArgument> arguments;
            try
            {
                arguments = attribute.ConstructorArguments
                    .Concat(attribute.Fields.Select(named => named.Argument))
                    .Concat(attribute.Properties.Select(named => named.Argument))
                    .ToList();
            }
            catch (AssemblyResolutionException failure)
            {
                // The arguments name an enum of an assembly that cannot be found, so its size is not known.
                Unresolved.Add(new UnresolvedUse(owner, failure.AssemblyReference.Name));
                continue;
            }

            foreach (var argument in arguments)
            {
                ReadArgument(owner, argument);
            }
        }
    }

    private void ReadArgument(TypeDefinition owner, CustomAttributeArgument argument)
    {
        NameType(owner, argument.Type, Place.None);
        switch (argument.Value)
        {
            case TypeReference type:
                NameType(owner, type, Place.None);
                break;
            case string text:
                Literals.Add(new LiteralUse(owner, text, Place.None));
                break;
            case CustomAttributeArgument boxed:
                ReadArgument(owner, boxed);
                break;
            case CustomAttributeArgument[] items:
                foreach (var item in items)
                {
                    ReadArgument(owner, item);
                }

                break;
        }
    }

    /// <summary>The index of the local an instruction loads or stores, if it does.</summary>
    private static int? LocalIndex(Instruction instruction) => instruction.OpCode.Code switch
    {
        Code.Ldloc_0 or Code.Stloc_0 => 0,
        Code.Ldloc_1 or Code.Stloc_1 => 1,
        Code.Ldloc_2 or Code.Stloc_2 => 2,
        Code.Ldloc_3 or Code.Stloc_3 => 3,
        _ => (instruction.Operand as VariableDefinition)?.Index,
    };

    /// <summary>The source file and line of each instruction of a method, from its sequence points.</summary>
    private sealed class Places
    {
        private readonly List<SequencePoint> _points;
        private readonly string _root;

        public Places(MethodDefinition method, string root)
        {
            _root = root;
            _points = method.DebugInformation.HasSequencePoints
                ? method.DebugInformation.SequencePoints.Where(point => !point.IsHidden).OrderBy(point => point.Offset).ToList()
                : [];
        }

        /// <summary>The nearest sequence point at or before the instruction that is not hidden.</summary>
        public Place Of(Instruction instruction)
        {
            SequencePoint? found = null;
            foreach (var point in _points)
            {
                if (point.Offset > instruction.Offset)
                {
                    break;
                }

                found = point;
            }

            return found is null ? Place.None : new Place(SourcePath(found.Document.Url), found.StartLine);
        }

        private string SourcePath(string url)
        {
            if (url.StartsWith("/_/", StringComparison.Ordinal))
            {
                return url[3..];
            }

            return Path.IsPathRooted(url) && RepositoryPaths.IsWithin(Path.GetFullPath(url), _root)
                ? RepositoryPaths.Relative(_root, url)
                : url.Replace('\\', '/');
        }
    }
}
