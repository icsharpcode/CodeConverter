using ICSharpCode.CodeConverter.Util.FromRoslyn;
using ICSharpCode.CodeConverter.VB.Trivia;
using ExpressionSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ExpressionSyntax;
using SyntaxFactory = Microsoft.CodeAnalysis.VisualBasic.SyntaxFactory;

namespace ICSharpCode.CodeConverter.VB;

/// <summary>
/// C# lets a member that implements or overrides another leave out the default values of its optional parameters, but VB matches
/// Optional and the default value as part of the signature: without them the member implements nothing (BC30401, BC30149) or overrides
/// nothing (BC30308). Such a parameter repeats the default of the parameter it implements or overrides.
/// https://learn.microsoft.com/en-us/dotnet/visual-basic/language-reference/error-messages/cannot-override-because-they-differ-by-optional-parameters
/// </summary>
internal class InheritedParameterDefaults
{
    private readonly CommonConversions _commonConversions;
    private readonly Compilation _compilation;
    private readonly Dictionary<ISymbol, ISymbol[]> _baseMembers = new(SymbolEqualityComparer.Default);

    public InheritedParameterDefaults(CommonConversions commonConversions, Compilation compilation)
    {
        _commonConversions = commonConversions;
        _compilation = compilation;
    }

    public ExpressionSyntax InheritedDefaultOrNull(IParameterSymbol parameter)
    {
        if (parameter == null || parameter.IsOptional || HasOverloadForFewerArguments(parameter.ContainingSymbol)) return null;
        var inherited = InheritedParameters(parameter).FirstOrDefault(p => p.HasExplicitDefaultValue);
        return inherited != null && IsOptionalInVb(inherited) ? DefaultValueExpression(inherited) : null;
    }

    /// <summary>
    /// A call without the optional arguments can only mean another overload in C#, but VB could choose this member once it has defaults.
    /// It prefers an overload in the same type with the same leading parameters. Otherwise the compile error is better than calling the wrong one.
    /// </summary>
    private bool HasOverloadForFewerArguments(ISymbol member)
    {
        var parameters = member.GetParameters();
        return member.ContainingType.GetBaseTypesAndThis().SelectMany(t => t.GetMembers(member.Name)).Any(other => {
            var otherParameters = other.GetParameters();
            var leading = otherParameters.Zip(parameters, (o, p) => (Other: o, Own: p)).ToArray();
            var isPreferredOrSameSignature = otherParameters.Length <= parameters.Length
                && (otherParameters.Length == parameters.Length || SymbolEqualityComparer.Default.Equals(other.ContainingType, member.ContainingType))
                && leading.All(l => SymbolEqualityComparer.Default.Equals(l.Other.Type, l.Own.Type));
            return !isPreferredOrSameSignature
                && otherParameters.Count(p => !p.IsOptional && !p.IsParams) < parameters.Length
                && leading.All(l => l.Other.IsParams || l.Other.Type.TypeKind == TypeKind.TypeParameter || CanTakeSameArgument(l.Other.Type, l.Own.Type));
        });
    }

    private bool CanTakeSameArgument(ITypeSymbol a, ITypeSymbol b) =>
        _compilation.ClassifyCommonConversion(a, b).IsImplicit || _compilation.ClassifyCommonConversion(b, a).IsImplicit;

    /// <remarks>
    /// A C# parameter given its default by [Optional, DefaultParameterValue] or [DateTimeConstant] attributes converts to a VB parameter
    /// with the same attributes, which VB doesn't treat as Optional, so its implementations and overrides mustn't be Optional either.
    /// </remarks>
    private static bool IsOptionalInVb(IParameterSymbol parameter) =>
        !parameter.Locations.Any(l => l.IsInSource)
        || parameter.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is CSSyntax.ParameterSyntax { Default: not null });

    /// <remarks>
    /// The implemented and overridden members, following overrides that leave the default out too: VB needs them to repeat it as well.
    /// </remarks>
    private IEnumerable<IParameterSymbol> InheritedParameters(IParameterSymbol parameter)
    {
        foreach (var baseParameter in BaseMembers(parameter.ContainingSymbol).Select(m => m.GetParameters().ElementAtOrDefault(parameter.Ordinal)).Where(p => p != null)) {
            yield return baseParameter;
            foreach (var inherited in InheritedParameters(baseParameter)) yield return inherited;
        }
    }

    private ISymbol[] BaseMembers(ISymbol member)
    {
        if (!_baseMembers.TryGetValue(member, out var baseMembers)) {
            baseMembers = member.ExplicitInterfaceImplementations().Concat(ImplicitlyImplementedMembers(member)).Append(member.OverriddenMember())
                .Where(m => m != null).ToArray();
            _baseMembers.Add(member, baseMembers);
        }
        return baseMembers;
    }

    private static IEnumerable<ISymbol> ImplicitlyImplementedMembers(ISymbol member) =>
        member.ContainingType is { } type
            ? type.AllInterfaces.SelectMany(i => i.GetMembers(member.Name))
                .Where(m => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(m), member))
            : Enumerable.Empty<ISymbol>();

    /// <remarks>
    /// The generator writes the constant culture-invariantly with its VB type character, and Double.NaN, Date and the like as VB spells them.
    /// </remarks>
    private ExpressionSyntax DefaultValueExpression(IParameterSymbol parameter)
    {
        var value = parameter.GetValidExplicitDefaultValueOrNull();
        if (value == null) return VisualBasicSyntaxFactory.NothingExpression;
        var type = parameter.Type.GetNullableUnderlyingType() ?? parameter.Type;
        var literal = (ExpressionSyntax)_commonConversions.VbSyntaxGenerator.LiteralExpression(value);
        if (type.TypeKind != TypeKind.Enum) return literal;
        var enumMember = type.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(f => f.HasConstantValue && Equals(f.ConstantValue, value));
        return enumMember == null
            ? (ExpressionSyntax)_commonConversions.VbSyntaxGenerator.CastExpression(type, literal)
            : SyntaxFactory.SimpleMemberAccessExpression(_commonConversions.GetFullyQualifiedNameSyntax(type),
                SyntaxFactory.IdentifierName(CommonConversions.IdentifierEscapedIfKeyword(enumMember.Name)));
    }
}
