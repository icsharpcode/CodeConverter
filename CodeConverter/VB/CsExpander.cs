using ICSharpCode.CodeConverter.CSharp;
using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;

namespace ICSharpCode.CodeConverter.VB;

internal class CsExpander : ISyntaxExpander
{
    public static ISyntaxExpander Instance { get; } = new CsExpander();

    public SyntaxNode ExpandNode(SyntaxNode node, SemanticModel semanticModel,
        Workspace workspace)
    {
        SyntaxNode expandedNode = Simplifier.Expand(node, semanticModel, workspace);
        return WithNameableNameOfOperands(WithNativeIntegerKeywords(WithoutGlobalOverqualification(expandedNode)), node, semanticModel);
    }

    /// <summary>
    /// The operand of nameof only supplies a name, but the expansion may cast it, e.g. nameof(Style) within the class Style becomes
    /// nameof((Style)Style), whose VB form NameOf(CType(Style, Style)) has no name (BC37244). Its qualification is kept where VB allows it.
    /// </summary>
    private static SyntaxNode WithNameableNameOfOperands(SyntaxNode expandedNode, SyntaxNode originalNode, SemanticModel semanticModel)
    {
        if (originalNode is ExpressionSyntax { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax outer } } operand && outer.IsNameOf(semanticModel)) {
            return NameableOperand((ExpressionSyntax)expandedNode, operand, semanticModel);
        }
        // The expansion neither adds, removes nor reorders invocations, so the operands correspond by position
        var replacements = NameOfLikeInvocations(expandedNode).Zip(NameOfLikeInvocations(originalNode), (expanded, original) => (Expanded: expanded, Original: original))
            .Where(i => i.Original.IsNameOf(semanticModel))
            .ToDictionary(i => OnlyArgument(i.Expanded), i => NameableOperand(OnlyArgument(i.Expanded), OnlyArgument(i.Original), semanticModel));
        return replacements.Any() ? expandedNode.ReplaceNodes(replacements.Keys, (expanded, _) => replacements[expanded]) : expandedNode;
    }

    private static IEnumerable<InvocationExpressionSyntax> NameOfLikeInvocations(SyntaxNode node) =>
        node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()
            .Where(i => i is { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments.Count: 1 });

    private static ExpressionSyntax OnlyArgument(InvocationExpressionSyntax invocation) => invocation.ArgumentList.Arguments[0].Expression;

    private static ExpressionSyntax NameableOperand(ExpressionSyntax expanded, ExpressionSyntax original, SemanticModel semanticModel) =>
        NameableOperandWithoutTrivia(WithoutCasts(expanded), original, semanticModel).WithTriviaFrom(expanded);

    /// <remarks>
    /// The expansion replaces an alias by the name of its target, and qualifies an instance member with its declaring type. VB allows that for
    /// NameOf(Style.Font), but not for NameOf(Style.Font.Size) (BC30469). A protected member has to be accessed through the current type (BC30389).
    /// </remarks>
    private static ExpressionSyntax NameableOperandWithoutTrivia(ExpressionSyntax expanded, ExpressionSyntax original, SemanticModel semanticModel)
    {
        if (original is IdentifierNameSyntax name && semanticModel.GetAliasInfo(name) != null) return original;

        var leftMost = original.FollowProperty(e => (e as MemberAccessExpressionSyntax)?.Expression).Last();
        var symbolInfo = semanticModel.GetSymbolInfo(leftMost);
        var symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
        if (symbol is not { IsStatic: false, Kind: SymbolKind.Field or SymbolKind.Property or SymbolKind.Event or SymbolKind.Method }) return expanded;
        if (original != leftMost) return original;

        // A protected internal member is accessible through its declaring type within its assembly
        var needsInheritingType = symbol.DeclaredAccessibility is Accessibility.Protected or Accessibility.ProtectedAndInternal ||
            symbol.DeclaredAccessibility == Accessibility.ProtectedOrInternal && !SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, semanticModel.Compilation.Assembly);
        return needsInheritingType && expanded is MemberAccessExpressionSyntax qualified && InheritingTypeName(symbol.ContainingType, semanticModel.GetEnclosingSymbol(original.SpanStart)) is { } typeName
            ? qualified.WithExpression(typeName)
            : expanded;
    }

    /// <returns>The name of the innermost type around the position that inherits from the type, null if that is the type itself</returns>
    private static ExpressionSyntax InheritingTypeName(INamedTypeSymbol declaringType, ISymbol enclosingSymbol)
    {
        var enclosingType = (enclosingSymbol as INamedTypeSymbol ?? enclosingSymbol?.ContainingType)
            .FollowProperty(t => t.ContainingType).FirstOrDefault(t => t.InheritsFromOrEquals(declaringType));
        if (enclosingType == null || SymbolEqualityComparer.Default.Equals(enclosingType.OriginalDefinition, declaringType.OriginalDefinition)) return null;
        return SyntaxFactory.ParseExpression(enclosingType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
    }

    private static ExpressionSyntax WithoutCasts(ExpressionSyntax expression) => expression switch {
        CastExpressionSyntax cast => WithoutCasts(cast.Expression),
        ParenthesizedExpressionSyntax parenthesized => WithoutCasts(parenthesized.Expression),
        _ => expression
    };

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