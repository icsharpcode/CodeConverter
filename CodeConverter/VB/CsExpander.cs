using ICSharpCode.CodeConverter.CSharp;
using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Simplification;

namespace ICSharpCode.CodeConverter.VB;

internal class CsExpander : ISyntaxExpander
{
    public static ISyntaxExpander Instance { get; } = new CsExpander();

    public SyntaxNode ExpandNode(SyntaxNode node, SemanticModel semanticModel,
        Workspace workspace)
    {
        SyntaxNode expandedNode = Simplifier.Expand(node, semanticModel, workspace);
        return WithNativeIntegerKeywords(WithoutGlobalOverqualification(WithVirtualCallsOnThis(expandedNode, node, semanticModel, workspace)));
    }

    /// <summary>
    /// The expansion qualifies an inherited member with "base", but unlike the unqualified name, MyBase.M() doesn't call an override of M in a derived class.
    /// </summary>
    private static SyntaxNode WithVirtualCallsOnThis(SyntaxNode expandedNode, SyntaxNode originalNode, SemanticModel semanticModel, Workspace workspace)
    {
        var addedBases = expandedNode.DescendantNodesAndSelf().OfType<BaseExpressionSyntax>()
            .Where(b => b.Parent is MemberAccessExpressionSyntax parent && parent.HasAnnotation(Simplifier.Annotation)).ToArray();
        if (!addedBases.Any() || semanticModel.GetEnclosingSymbol(originalNode.SpanStart)?.ContainingType is not { } type) return expandedNode;
        var castTargets = DeclaringTypesToCastTo(addedBases, type, originalNode, semanticModel);
        var generator = SyntaxGenerator.GetGenerator(workspace, LanguageNames.CSharp);
        return expandedNode.ReplaceNodes(addedBases, (original, rewritten) => {
            var name = ((MemberAccessExpressionSyntax)original.Parent).Name.Identifier.ValueText;
            if (IsOverridableAndFoundThroughMe(name, type, originalNode, semanticModel)) return SyntaxFactory.ThisExpression().WithTriviaFrom(original);
            if (castTargets.TryGetValue(original, out var declaringType)) {
                return SyntaxFactory.ParenthesizedExpression(SyntaxFactory.CastExpression((TypeSyntax)generator.TypeExpression(declaringType), SyntaxFactory.ThisExpression())).WithTriviaFrom(original);
            }
            return rewritten;
        });
    }

    /// <summary>
    /// Where MyBase has to stay for VB to find the member, a cast of Me to the member's declaring type finds it too and still reaches an override.
    /// VB (like C#) doesn't allow a protected member to be accessed through a base type, so MyBase stays for one.
    /// </summary>
    /// <remarks>The expansion adds "base" to the implicit references to inherited instance members in document order, so they pair up with the original names.</remarks>
    private static Dictionary<BaseExpressionSyntax, INamedTypeSymbol> DeclaringTypesToCastTo(BaseExpressionSyntax[] addedBases, INamedTypeSymbol type, SyntaxNode originalNode, SemanticModel semanticModel)
    {
        var inheritedMembers = originalNode.DescendantNodesAndSelf().OfType<SimpleNameSyntax>()
            .Where(n => !(n.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == n) && n.Parent is not MemberBindingExpressionSyntax and not QualifiedNameSyntax)
            .Select(n => (Name: n.Identifier.ValueText, Symbol: semanticModel.GetSymbolInfo(n).Symbol))
            .Where(m => m.Symbol is IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol && !m.Symbol.IsStatic
                && !SymbolEqualityComparer.Default.Equals(m.Symbol.ContainingType.OriginalDefinition, type.OriginalDefinition))
            .ToArray();
        var names = addedBases.Select(b => ((MemberAccessExpressionSyntax)b.Parent).Name.Identifier.ValueText).ToArray();
        if (!inheritedMembers.Select(m => m.Name).SequenceEqual(names)) return new Dictionary<BaseExpressionSyntax, INamedTypeSymbol>();
        return addedBases.Zip(inheritedMembers, (b, m) => (Base: b, m.Symbol))
            .Where(p => (p.Symbol.IsVirtual || p.Symbol.IsOverride || p.Symbol.IsAbstract) && semanticModel.Compilation.IsSymbolAccessibleWithin(p.Symbol, type, p.Symbol.ContainingType))
            .ToDictionary(p => p.Base, p => p.Symbol.ContainingType);
    }

    /// <remarks>
    /// VB also finds the type's own members by that name, ignoring case and whether C# could call them. One that isn't an overload hides the inherited member,
    /// and an overload can be a better match than in C# (Double for a Decimal argument), unless each argument already has its parameter's type
    /// and no parameter is ByRef, which VB doesn't tell apart at the call.
    /// In those cases the member stays qualified with MyBase, which doesn't reach an override but does call the right overload.
    /// </remarks>
    private static bool IsOverridableAndFoundThroughMe(string name, INamedTypeSymbol type, SyntaxNode originalNode, SemanticModel semanticModel)
    {
        if (!type.GetBaseTypes().SelectMany(t => t.GetMembers(name)).Any(m => m.IsVirtual || m.IsOverride || m.IsAbstract)) return false;
        var ownNamesakes = type.GetMembers().Where(m => VbNamesDeclaredBy(m).Any(n => CaseInsensitiveComparison.Equals(n, name))).ToArray();
        return ownNamesakes.All(m => m is IMethodSymbol method && m.Name == name && method.Parameters.All(p => p.RefKind == RefKind.None)) &&
            (!ownNamesakes.Any() || originalNode.DescendantNodesAndSelf().OfType<SimpleNameSyntax>()
                .Where(n => n.Identifier.ValueText == name && !(n.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == n))
                .All(n => ArgumentsHaveParameterTypes(n, semanticModel)));
    }

    /// <summary>
    /// Besides its own name, a VB auto-property declares a backing field _Name, and an event without accessors a field NameEvent.
    /// They convert from the C# members that have a backing field.
    /// </summary>
    private static IEnumerable<string> VbNamesDeclaredBy(ISymbol member)
    {
        yield return member.Name;
        if (member is IPropertySymbol { IsAbstract: false } && member.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is PropertyDeclarationSyntax { AccessorList.Accessors: var accessors }
                && accessors.All(accessor => accessor.Body == null && accessor.ExpressionBody == null))) {
            yield return "_" + member.Name;
        }
        if (member is IEventSymbol && member.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is VariableDeclaratorSyntax)) yield return member.Name + "Event";
    }

    private static bool ArgumentsHaveParameterTypes(SimpleNameSyntax name, SemanticModel semanticModel) =>
        name.Parent is InvocationExpressionSyntax { ArgumentList.Arguments: var arguments } && semanticModel.GetSymbolInfo(name).Symbol is IMethodSymbol { Parameters: var parameters } &&
        arguments.Count == parameters.Length && arguments.Zip(parameters, (a, p) => a.NameColon == null && p.RefKind == RefKind.None && SymbolEqualityComparer.Default.Equals(semanticModel.GetTypeInfo(a.Expression).Type, p.Type)).All(same => same);

    /// <summary>
    /// Roslyn displays System.IntPtr/UIntPtr with the C# keywords nint/nuint (the same types since C# 11), so the expansion
    /// qualifies them as System.nint/System.nuint, which don't exist. Put the keyword back so the name still binds.
    /// </summary>
    private static SyntaxNode WithNativeIntegerKeywords(SyntaxNode expandedNode)
    {
        var qualifiedNativeIntegers = expandedNode.DescendantNodesAndSelf()
            .Where(n => n is QualifiedNameSyntax { Left: var left, Right: var right } && IsSystemNamespace(left) && IsNativeIntegerKeyword(right)
                        || n is MemberAccessExpressionSyntax { Expression: var expression, Name: var name } && IsSystemNamespace(expression) && IsNativeIntegerKeyword(name))
            .ToArray();
        if (!qualifiedNativeIntegers.Any()) return expandedNode;
        return expandedNode.ReplaceNodes(qualifiedNativeIntegers, (original, _) => {
            var keyword = original is QualifiedNameSyntax q ? q.Right : ((MemberAccessExpressionSyntax)original).Name;
            return keyword.WithTriviaFrom(original);
        });
    }

    private static bool IsNativeIntegerKeyword(SimpleNameSyntax name) => name is IdentifierNameSyntax { IsNint: true } or IdentifierNameSyntax { IsNuint: true };

    private static bool IsSystemNamespace(ExpressionSyntax expression) => expression switch {
        IdentifierNameSyntax id => id.Identifier.ValueText == nameof(System),
        AliasQualifiedNameSyntax alias => alias.Alias.IsGlobalId() && alias.Name.Identifier.ValueText == nameof(System),
        _ => false
    };

    /// <summary>
    /// The VB reduction step doesn't seem to reduce things qualified with global, so don't add it anywhere it isn't already
    /// </summary>
    private static SyntaxNode WithoutGlobalOverqualification(SyntaxNode expandedNode)
    {
        var aliasNodes = expandedNode.GetAnnotatedNodes(Simplifier.Annotation).Select(syntaxNode =>
            LeftMostDescendant(syntaxNode).Parent).OfType<AliasQualifiedNameSyntax>().Where(n => n.Alias.IsGlobalId()).ToArray();
        if (aliasNodes.Any()) {
            return expandedNode.ReplaceNodes(aliasNodes, (_, rewrite) => rewrite.Name.WithLeadingTrivia(rewrite.GetLeadingTrivia()));
        }
        return expandedNode;
    }

    public bool ShouldExpandWithinNode(SyntaxNode node, SemanticModel semanticModel)
    {
        return !ShouldExpandNode(node, semanticModel);
    }

    public bool ShouldExpandNode(SyntaxNode node, SemanticModel semanticModel)
    {
        return (node is NameSyntax || node is MemberAccessExpressionSyntax) && !IsOriginalSymbolGenericMethod(semanticModel, node);
    }

    private static SyntaxNode LeftMostDescendant(SyntaxNode expandedNode)
    {
        var id = expandedNode.FollowProperty(n => n.ChildNodes().FirstOrDefault()).LastOrDefault();
        return id;
    }

    private static bool IsOriginalSymbolGenericMethod(SemanticModel semanticModel, SyntaxNode node)
    {
        return semanticModel.GetSymbolInfo(node).Symbol.IsGenericMethod();
    }
}