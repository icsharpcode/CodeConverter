
namespace ICSharpCode.CodeConverter.VB;

internal static class SemanticModelSymbolSetExtensions
{

    public static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsPerScope(this SemanticModel semanticModel, ISymbol symbol)
    {
        return GetCsLocalSymbolsPerScope(semanticModel, symbol).Select(y => y.Distinct(SymbolEqualityComparer.IncludeNullability))
            .Concat(GetCsSymbolsClashingWithValueParameter(semanticModel, symbol));
    }

    /// <remarks>
    /// In VB the "value" parameter of a Set, AddHandler or RemoveHandler is in scope in its body like any other parameter,
    /// so a variable there can't share its name (BC30734, BC36641), and a loop variable without "As" reuses it.
    /// C# declares the parameter implicitly, so the variables are renamed. These sets leave out the property or event,
    /// which can share its name with "value".
    /// </remarks>
    private static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsClashingWithValueParameter(SemanticModel semanticModel, ISymbol symbol)
    {
        var accessors = symbol switch {
            IPropertySymbol p => new[] { p.SetMethod },
            IEventSymbol e => new[] { e.AddMethod, e.RemoveMethod },
            _ => Array.Empty<IMethodSymbol>()
        };
        var kinds = new[] { SymbolKind.Local, SymbolKind.Parameter };
        return accessors.Where(a => a != null)
            .SelectMany(a => DeclarationWhereNotNull<CSSyntax.AccessorDeclarationSyntax, CS.CSharpSyntaxNode>(a, GetAccessorBody).Where(x => x.SyntaxTree == semanticModel.SyntaxTree))
            .SelectMany(GetDeepestScopes)
            .Select(scope => semanticModel.LookupSymbols(scope.SpanStart).Where(x => x.MatchesKind(kinds)));
    }

    private static CS.CSharpSyntaxNode GetAccessorBody(CSSyntax.AccessorDeclarationSyntax accessor) => (CS.CSharpSyntaxNode)accessor.ExpressionBody ?? accessor.Body;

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
    public static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsDeclaredByMethod<TNode>(SemanticModel semanticModel, IMethodSymbol methodSymbol, Func<TNode, CS.CSharpSyntaxNode> selectWhereNotNull, SymbolKind[] kinds)
    {
        if (methodSymbol == null) {
            return Enumerable.Empty<IEnumerable<ISymbol>>();
        }
        var bodies = DeclarationWhereNotNull(methodSymbol, selectWhereNotNull).Where(x => x.SyntaxTree == semanticModel.SyntaxTree);
        return bodies.SelectMany(GetDeepestScopes).Select(scope => GetSymbolsToKeepDistinct(semanticModel, methodSymbol, scope, kinds));
    }

    /// <remarks>
    /// In VB there's a special extra local defined with the same name as a Function or Get, so the member is included in the conflict analysis.
    /// A Sub or Set has no such local, and a variable can also be named like a type parameter of its class.
    /// Those are only included for the variables of a block, where the rename also avoids less direct clashes, e.g. a generic call to the Sub within itself, or a field named like the type parameter.
    /// For other variables the rename would be needless, and change the member names inferred from them, e.g. "new { total }".
    /// </remarks>
    private static IEnumerable<ISymbol> GetSymbolsToKeepDistinct(SemanticModel semanticModel, IMethodSymbol methodSymbol, CS.CSharpSyntaxNode scope, SymbolKind[] kinds)
    {
        var member = methodSymbol.AssociatedSymbol ?? methodSymbol;
        var symbols = LookupSymbols(scope).Append(member).ToArray();
        if (scope is CSSyntax.BlockSyntax) return symbols;

        var namesOfBlockVariables = new HashSet<string>(LookupSymbols(scope.FirstAncestorOrSelf<CSSyntax.BlockSyntax>())
            .Where(x => !MayShareNameWithVariable(x)).Select(SymbolRenamer.GetName), StringComparer.OrdinalIgnoreCase);
        return symbols.Where(x => !MayShareNameWithVariable(x) || namesOfBlockVariables.Contains(SymbolRenamer.GetName(x)));

        IEnumerable<ISymbol> LookupSymbols(CS.CSharpSyntaxNode node) => semanticModel.LookupSymbols(node.SpanStart).Where(x => x.MatchesKind(kinds));

        bool MayShareNameWithVariable(ISymbol symbol) =>
            symbol is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Type } || methodSymbol.ReturnsVoid && SymbolEqualityComparer.Default.Equals(symbol, member);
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