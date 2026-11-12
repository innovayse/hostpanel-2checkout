using System.Reflection;
using System.Reflection.Emit;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Architecture;

/// <summary>
/// Pins the layer rules of the plugin: Domain depends on nothing of ours, Application depends on Domain and its own
/// ports, and only Infrastructure knows the outside world. The one exception is the entry point, which composes the
/// layers. The check reads the signatures, the local variables and the instructions of every member through reflection,
/// private ones included, so a type that is only constructed is seen as well.
/// </summary>
public sealed class LayerDependencyTests
{
    /// <summary>The root namespace of the plugin.</summary>
    private const string Root = "Innovayse.Hostpanel.Plugins.TwoCheckout";

    /// <summary>The members the reflection walk looks at: everything declared on the type itself.</summary>
    private const BindingFlags AllMembers =
        BindingFlags.Public
        | BindingFlags.NonPublic
        | BindingFlags.Instance
        | BindingFlags.Static
        | BindingFlags.DeclaredOnly;

    /// <summary>The plugin assembly.</summary>
    private static readonly Assembly PluginAssembly = typeof(TwoCheckoutPaymentGateway).Assembly;

    /// <summary>
    /// Every one-byte and two-byte IL opcode by its value, so a method body can be walked instruction by instruction.
    /// </summary>
    private static readonly Dictionary<ushort, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(op => (ushort)op.Value);

    /// <summary>Domain rules and value types never reach the other layers.</summary>
    [Fact]
    public void Domain_DoesNotReferenceApplicationOrInfrastructure()
    {
        var offences = Offences(TypesIn("Domain"), Root + ".Application", Root + ".Infrastructure");

        Assert.Empty(offences);
    }

    /// <summary>Domain stays free of HTTP, configuration and logging.</summary>
    [Fact]
    public void Domain_DoesNotReferenceHttpConfigurationOrLogging()
    {
        var offences = Offences(
            TypesIn("Domain"),
            "System.Net.Http",
            "Microsoft.Extensions.Configuration",
            "Microsoft.Extensions.Logging");

        Assert.Empty(offences);
    }

    /// <summary>
    /// Application talks to the outside only through its ports; the entry point alone composes Infrastructure.
    /// </summary>
    [Fact]
    public void Application_DoesNotReferenceInfrastructure_ExceptTheEntryPoint()
    {
        var types = TypesIn("Application").Where(t => Outermost(t) != typeof(TwoCheckoutPaymentGateway));

        var offences = Offences(types, Root + ".Infrastructure");

        Assert.Empty(offences);
    }

    /// <summary>
    /// The exemption of the entry point is narrow: it may name only the adapters it builds (the API client with its
    /// options) and nothing else of Infrastructure, so every other dependency goes through a port, and the setting keys
    /// and the vendor failure type live in Application.
    /// </summary>
    [Fact]
    public void EntryPoint_NamesOnlyTheAdaptersItComposes()
    {
        var allowed = new[]
        {
            Root + ".Infrastructure.TwoCheckoutApiClient",
            Root + ".Infrastructure.Configuration.TwoCheckoutClientOptions",
        };
        var gateway = TypesIn("Application").Where(t => Outermost(t) == typeof(TwoCheckoutPaymentGateway));

        var named = gateway
            .SelectMany(ReferencedTypes)
            .Select(t => t.FullName)
            .Where(name => name is not null && IsUnder(name, Root + ".Infrastructure"))
            .Distinct()
            .ToList();

        Assert.NotEmpty(named);
        Assert.Empty(named.Except(allowed));
    }

    /// <summary>Infrastructure implements the ports of Application and never reaches back to the entry point.</summary>
    [Fact]
    public void Infrastructure_DoesNotReferenceTheEntryPoint()
    {
        var offences = Offences(TypesIn("Infrastructure"), typeof(TwoCheckoutPaymentGateway).FullName!);

        Assert.Empty(offences);
    }

    /// <summary>Every layer holds types, so the checks above cannot pass by looking at nothing.</summary>
    /// <param name="layer">The layer folder.</param>
    [Theory]
    [InlineData("Domain")]
    [InlineData("Application")]
    [InlineData("Infrastructure")]
    public void EveryLayer_HoldsTypes(string layer)
    {
        Assert.NotEmpty(TypesIn(layer));
    }

    /// <summary>
    /// No type of the plugin sits outside the three layer folders (types the compiler embeds are not the plugin's).
    /// </summary>
    [Fact]
    public void EveryType_LivesInALayer()
    {
        var stray = PluginAssembly.GetTypes()
            .Where(t => IsUnder(t.Namespace, Root))
            .Where(t => !IsInLayer(t, "Domain") && !IsInLayer(t, "Application") && !IsInLayer(t, "Infrastructure"))
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(stray);
    }

    /// <summary>Lists the types of one layer, nested and compiler generated ones included.</summary>
    /// <param name="layer">The layer folder.</param>
    /// <returns>The types.</returns>
    private static List<Type> TypesIn(string layer)
    {
        return PluginAssembly.GetTypes().Where(t => IsInLayer(t, layer)).ToList();
    }

    /// <summary>Tells whether a type belongs to a layer by its namespace.</summary>
    /// <param name="type">The type.</param>
    /// <param name="layer">The layer folder.</param>
    /// <returns><see langword="true"/> when the namespace is the layer's or below it.</returns>
    private static bool IsInLayer(Type type, string layer)
    {
        return IsUnder(type.Namespace, Root + "." + layer);
    }

    /// <summary>Tells whether a namespace is the prefix itself or lies below it.</summary>
    /// <param name="ns">The namespace, possibly <see langword="null"/>.</param>
    /// <param name="prefix">The prefix.</param>
    /// <returns><see langword="true"/> for the prefix itself or anything below it.</returns>
    private static bool IsUnder(string? ns, string prefix)
    {
        return ns is not null && (ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal));
    }

    /// <summary>Finds the type a nested type was declared in, however deep.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The outermost declaring type, or the type itself.</returns>
    private static Type Outermost(Type type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    /// <summary>Finds every reference from the given types to a forbidden namespace or type.</summary>
    /// <param name="types">The types to inspect.</param>
    /// <param name="forbidden">The forbidden namespace or full type name prefixes.</param>
    /// <returns>One line per offence, naming the type and what it references.</returns>
    private static List<string> Offences(IEnumerable<Type> types, params string[] forbidden)
    {
        var offences = new List<string>();
        foreach (var type in types)
        {
            foreach (var referenced in ReferencedTypes(type))
            {
                var name = referenced.FullName ?? referenced.Namespace;
                if (name is not null && forbidden.Any(f => IsUnder(name, f)))
                {
                    offences.Add($"{type.FullName} references {name}");
                }
            }
        }

        return offences.Distinct().ToList();
    }

    /// <summary>
    /// Collects the types a type mentions: base type, interfaces, fields, properties, method and constructor signatures
    /// and locals, and every type, method and field the instructions of its bodies name. The instructions matter
    /// because a type that is only built and handed on (<c>return new Client(...)</c>) appears in no signature and no
    /// local variable.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The mentioned types, generic arguments and element types unwrapped.</returns>
    private static IEnumerable<Type> ReferencedTypes(Type type)
    {
        var found = new List<Type>();
        if (type.BaseType is not null)
        {
            found.Add(type.BaseType);
        }

        found.AddRange(type.GetInterfaces());
        found.AddRange(type.GetFields(AllMembers).Select(f => f.FieldType));
        found.AddRange(type.GetProperties(AllMembers).Select(p => p.PropertyType));
        foreach (var method in type.GetMethods(AllMembers))
        {
            found.Add(method.ReturnType);
            found.AddRange(method.GetParameters().Select(p => p.ParameterType));
            found.AddRange(LocalsOf(method));
            found.AddRange(TokenTypes(method));
        }

        foreach (var constructor in type.GetConstructors(AllMembers))
        {
            found.AddRange(constructor.GetParameters().Select(p => p.ParameterType));
            found.AddRange(LocalsOf(constructor));
            found.AddRange(TokenTypes(constructor));
        }

        return found.SelectMany(Unwrap);
    }

    /// <summary>Reads the types of a member's local variables.</summary>
    /// <param name="member">The method or constructor.</param>
    /// <returns>The local variable types; empty for a member without a body.</returns>
    private static IEnumerable<Type> LocalsOf(MethodBase member)
    {
        return member.GetMethodBody()?.LocalVariables.Select(l => l.LocalType) ?? [];
    }

    /// <summary>Unwraps arrays, references and generic arguments down to the types they mention.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The type and everything it is built from.</returns>
    private static IEnumerable<Type> Unwrap(Type type)
    {
        yield return type;
        if (type.HasElementType && type.GetElementType() is { } element)
        {
            foreach (var inner in Unwrap(element))
            {
                yield return inner;
            }
        }

        if (type.IsConstructedGenericType)
        {
            foreach (var argument in type.GetGenericArguments().SelectMany(Unwrap))
            {
                yield return argument;
            }
        }
    }

    /// <summary>
    /// Lists the types a body names, by walking its IL instruction by instruction and resolving every metadata token
    /// operand: methods (their declaring, return and parameter types), types, fields (their declaring and field types)
    /// and the members behind <c>ldtoken</c>.
    /// </summary>
    /// <param name="member">The method or constructor.</param>
    /// <returns>The named types; empty for a member without a body.</returns>
    private static IEnumerable<Type> TokenTypes(MethodBase member)
    {
        var il = member.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            yield break;
        }

        var typeArguments = member.DeclaringType is { IsGenericType: true }
            ? member.DeclaringType.GetGenericArguments()
            : null;
        var methodArguments = member.IsGenericMethod ? member.GetGenericArguments() : null;
        var at = 0;
        while (at < il.Length)
        {
            var twoByte = il[at] == 0xFE;
            var op = OpCodesByValue[twoByte ? (ushort)(0xFE00 | il[at + 1]) : il[at]];
            at += twoByte ? 2 : 1;
            var namesAMember = op.OperandType is OperandType.InlineMethod
                or OperandType.InlineType
                or OperandType.InlineField
                or OperandType.InlineTok;
            if (namesAMember)
            {
                var token = BitConverter.ToInt32(il, at);
                var target = op.OperandType switch
                {
                    OperandType.InlineMethod => member.Module.ResolveMethod(token, typeArguments, methodArguments),
                    OperandType.InlineType => member.Module.ResolveType(token, typeArguments, methodArguments),
                    OperandType.InlineField => member.Module.ResolveField(token, typeArguments, methodArguments),
                    _ => member.Module.ResolveMember(token, typeArguments, methodArguments),
                };
                foreach (var named in TypesOf(target))
                {
                    yield return named;
                }
            }

            at += OperandSize(op.OperandType, il, at);
        }
    }

    /// <summary>Lists the types a metadata member mentions.</summary>
    /// <param name="target">The type, method, constructor or field a token resolved to.</param>
    /// <returns>The declaring type and, for a method, its return and parameter types, for a field its type.</returns>
    private static IEnumerable<Type> TypesOf(MemberInfo? target)
    {
        switch (target)
        {
            case Type type:
                yield return type;
                break;
            case MethodBase method:
                if (method.DeclaringType is not null)
                {
                    yield return method.DeclaringType;
                }

                if (method is MethodInfo info)
                {
                    yield return info.ReturnType;
                }

                foreach (var parameter in method.GetParameters())
                {
                    yield return parameter.ParameterType;
                }

                break;
            case FieldInfo field:
                if (field.DeclaringType is not null)
                {
                    yield return field.DeclaringType;
                }

                yield return field.FieldType;
                break;
        }
    }

    /// <summary>Gets the size in bytes of the operand that follows an opcode.</summary>
    /// <param name="operand">The operand kind of the opcode.</param>
    /// <param name="il">The method body.</param>
    /// <param name="at">Where the operand starts.</param>
    /// <returns>The number of bytes to skip.</returns>
    private static int OperandSize(OperandType operand, byte[] il, int at)
    {
        return operand switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
            _ => 4,
        };
    }
}
