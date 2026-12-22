
namespace ICSharpCode.CodeConverter.VB;

internal static class SemanticModelSymbolSetExtensions
{

    public static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsPerScope(this SemanticModel semanticModel, ISymbol symbol)
    {
        return GetCsLocalSymbolsPerScope(semanticModel, symbol).Select(y => y.Distinct(SymbolEqualityComparer.IncludeNullability));
    }

    private static IEnumerable<IEnumerable<ISymbol>> GetCsLocalSymbolsPerScope(SemanticModel semanticModel, ISymbol symbol)
    {
        switch (symbol) {
            case IMethodSymbol methodSymbol:
                return GetCsSymbolsDeclaredByMethod(semanticModel, methodSymbol, (CSSyntax.BaseMethodDeclarationSyntax n) => (CS.CSharpSyntaxNode)n.ExpressionBody ?? n.Body, new SymbolKind[] { SymbolKind.Local, SymbolKind.Parameter, SymbolKind.TypeParameter });
            case IPropertySymbol propertySymbol:
                return GetCsSymbolsDeclaredByProperty(semanticModel, propertySymbol);
            case IEventSymbol eventSymbol:
                return GetCsSymbolsDeclaredByEvent(semanticModel, eventSymbol);
            case IFieldSymbol fieldSymbol:
                return GetCsSymbolsDeclaredByField(semanticModel, fieldSymbol).Append(fieldSymbol).Yield();
            default:
                return Array.Empty<ISymbol>().Yield();
        }
    }

    /// <remarks>
    /// Only names that VB can't declare again are included, since a needless rename also changes the member names inferred from a variable, e.g. "new { total }":
    /// <list type="bullet">
    /// <item>A Function or Get has a special extra local with the name of the member (BC30290), but a Sub or Set hasn't.</item>
    /// <item>A variable can't be named like a type parameter of its method (BC32089), but can be named like one of its class.</item>
    /// </list>
    /// </remarks>
    public static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsDeclaredByMethod<TNode>(SemanticModel semanticModel, IMethodSymbol methodSymbol, Func<TNode, CS.CSharpSyntaxNode> selectWhereNotNull, SymbolKind[] kinds)
    {
        if (methodSymbol == null) {
            return Enumerable.Empty<IEnumerable<ISymbol>>();
        }
        var bodies = DeclarationWhereNotNull(methodSymbol, selectWhereNotNull).Where(x => x.SyntaxTree == semanticModel.SyntaxTree);
        var returnVariable = methodSymbol.ReturnsVoid ? Enumerable.Empty<ISymbol>() : (methodSymbol.AssociatedSymbol ?? methodSymbol).Yield();
        return bodies.SelectMany(GetDeepestScopes).Select(scope => semanticModel.LookupSymbols(scope.SpanStart)
            .Where(x => x.MatchesKind(kinds) && x is not ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Type })
            .Concat(returnVariable));
    }

    /// <summary>
    /// The innermost places where locals are in scope: looking up from each of them finds every local together with all those it can clash with.
    /// </summary>
    /// <remarks>
    /// Not every local is declared in a block: a statement can declare a variable for a body that isn't one,
    /// e.g. "for (int i = 0; i &lt; 3; i++) sum += i;", and the sections of a switch statement share its locals.
    /// </remarks>
    private static IEnumerable<CS.CSharpSyntaxNode> GetDeepestScopes(CS.CSharpSyntaxNode body)
    {
        return body.DescendantNodesAndSelf().Where(IsScope).Where(x => !x.DescendantNodes().Any(IsScope)).Cast<CS.CSharpSyntaxNode>();
    }

    private static bool IsScope(SyntaxNode node) => node is CSSyntax.BlockSyntax || IsBodyOfVariableDeclaringStatement(node) || IsFirstSwitchSection(node);

    /// <remarks>One section is enough for the locals its statements declare, since all sections of a switch statement see those. A case label's pattern variables aren't covered.</remarks>
    private static bool IsFirstSwitchSection(SyntaxNode node) =>
        node is CSSyntax.SwitchSectionSyntax section && section.Parent is CSSyntax.SwitchStatementSyntax switchStatement && switchStatement.Sections[0] == section;

    private static bool IsBodyOfVariableDeclaringStatement(SyntaxNode node) =>
        node.Parent switch {
            CSSyntax.ForStatementSyntax { Declaration: not null } s => s.Statement == node,
            CSSyntax.CommonForEachStatementSyntax s => s.Statement == node,
            CSSyntax.UsingStatementSyntax { Declaration: not null } s => s.Statement == node,
            CSSyntax.FixedStatementSyntax s => s.Statement == node,
            _ => false
        };

    private static IEnumerable<TResult> DeclarationWhereNotNull<TNode, TResult>(ISymbol symbol, Func<TNode, TResult> selectWhereNotNull)
    {
        return symbol.DeclaringSyntaxReferences.Select(d => d.GetSyntax()).OfType<TNode>().Select(selectWhereNotNull).Where(x => x != null);
    }

    private static IEnumerable<TResult> DeclarationWhereManyNotNull<TNode, TResult>(ISymbol symbol, Func<TNode, IEnumerable<TResult>> selectManyWhereNotNull)
    {
        return symbol.DeclaringSyntaxReferences.Select(d => d.GetSyntax()).OfType<TNode>().SelectMany(selectManyWhereNotNull).Where(x => x != null);
    }

    private static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsDeclaredByProperty(SemanticModel semanticModel, IPropertySymbol propertySymbol)
    {
        Func<CSSyntax.AccessorDeclarationSyntax, CS.CSharpSyntaxNode> getAccessorBody = (n) => (CS.CSharpSyntaxNode)n.ExpressionBody ?? n.Body;
        return GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.GetMethod, getAccessorBody, new SymbolKind[] { SymbolKind.Local, SymbolKind.Parameter, SymbolKind.TypeParameter })
            .Concat(GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.SetMethod, getAccessorBody, new SymbolKind[] { SymbolKind.Local, SymbolKind.TypeParameter }));
    }

    private static IEnumerable<ISymbol> GetCsSymbolsDeclaredByField(SemanticModel semanticModel, IFieldSymbol fieldSymbol)
    {
        return DeclarationWhereManyNotNull(fieldSymbol,
                (CSSyntax.BaseFieldDeclarationSyntax f) => f.Declaration.Variables.Select(v => v.Initializer?.Value))
            .SelectMany(i => semanticModel.LookupSymbols(i.SpanStart, fieldSymbol.ContainingType));
    }

    private static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsDeclaredByEvent(SemanticModel semanticModel, IEventSymbol propertySymbol)
    {
        var kinds = new SymbolKind[] { SymbolKind.Local, SymbolKind.TypeParameter };
        Func<CSSyntax.AccessorDeclarationSyntax, CS.CSharpSyntaxNode> getAccessorBody = (n) => (CS.CSharpSyntaxNode)n.ExpressionBody ?? n.Body;
        return GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.AddMethod, getAccessorBody, kinds)
            .Concat(GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.RemoveMethod, getAccessorBody, kinds));
    }
}