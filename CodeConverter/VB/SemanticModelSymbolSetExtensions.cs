
namespace ICSharpCode.CodeConverter.VB;

internal static class SemanticModelSymbolSetExtensions
{

    public static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsPerScope(this SemanticModel semanticModel, ISymbol symbol)
    {
        return GetCsLocalSymbolsPerScope(semanticModel, symbol).Select(y => y.Union(symbol.Yield(), SymbolEqualityComparer.IncludeNullability));
    }

    /// <remarks>
    /// In VB there's a special extra local defined with the same name as the method name, so the method symbol should be included in any conflict analysis
    /// </remarks>
    private static IEnumerable<IEnumerable<ISymbol>> GetCsLocalSymbolsPerScope(SemanticModel semanticModel, ISymbol symbol)
    {
        switch (symbol) {
            case IMethodSymbol methodSymbol:
                return GetCsSymbolsDeclaredByMethod(semanticModel, methodSymbol, (CSSyntax.BaseMethodDeclarationSyntax n) => (CS.CSharpSyntaxNode)n.ExpressionBody ?? n.Body, new SymbolKind[] { SymbolKind.Local, SymbolKind.Parameter, SymbolKind.TypeParameter, SymbolKind.RangeVariable });
            case IPropertySymbol propertySymbol:
                return GetCsSymbolsDeclaredByProperty(semanticModel, propertySymbol);
            case IEventSymbol eventSymbol:
                return GetCsSymbolsDeclaredByEvent(semanticModel, eventSymbol);
            case IFieldSymbol fieldSymbol:
                return GetCsSymbolsDeclaredByField(semanticModel, fieldSymbol).Yield();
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
        return bodies.SelectMany(body => GetSymbolsInScopeTogether(semanticModel, body, kinds));
    }

    /// <summary>
    /// For each symbol declared within <paramref name="body"/>, the symbols that are in scope where it's declared and could clash with it on case,
    /// plus one set of the symbols in scope throughout.
    /// </summary>
    /// <remarks>
    /// Starts from the declarations rather than from the syntax that makes a scope, because a local can be declared nearly anywhere an expression can be:
    /// "while (TryGet(out var i)) sum += i;", "o is string s", "case int i:", a catch filter, a lambda parameter, a query's range variable.
    /// Each has its own scoping rule, but a symbol that can clash with a declaration is always in scope at that declaration:
    /// C# doesn't allow a name to mean two things in overlapping scopes, so the scope of one of the two contains the other's declaration.
    /// Looking up each differently cased spelling of the name there therefore finds every clash, whatever syntax declared it.
    /// Only the spellings actually used are looked up, so a body without such names costs a single lookup.
    /// </remarks>
    private static IEnumerable<IEnumerable<ISymbol>> GetSymbolsInScopeTogether(SemanticModel semanticModel, CS.CSharpSyntaxNode body, SymbolKind[] kinds)
    {
        var inScopeThroughout = semanticModel.LookupSymbols(body.SpanStart).Where(s => s.MatchesKind(kinds)).ToArray();
        var declaredWithin = body.DescendantNodes().Select(n => (Node: n, Symbol: semanticModel.GetDeclaredSymbol(n)))
            .Where(d => d.Symbol != null && d.Symbol.MatchesKind(kinds)).ToArray();
#pragma warning disable RS1024 // Compare symbols correctly - analyzer bug, this compares strings
        var spellingsByName = inScopeThroughout.Concat(declaredWithin.Select(d => d.Symbol)).Select(s => s.Name)
            .ToLookup(n => n, StringComparer.OrdinalIgnoreCase);
#pragma warning restore RS1024
        var inScopeAtDeclarations = declaredWithin.Select(d => {
            var otherSpellings = spellingsByName[d.Symbol.Name].Distinct(StringComparer.Ordinal).Where(n => n != d.Symbol.Name);
            var others = otherSpellings.SelectMany(n => semanticModel.LookupSymbols(d.Node.SpanStart, name: n)).Where(s => s.MatchesKind(kinds));
            return others.Concat(d.Symbol.Yield());
        });
        return inScopeAtDeclarations.Prepend(inScopeThroughout).Select(InOrderOfPreferenceToKeepName);
    }

    /// <summary>
    /// New names are chosen for each set on its own, in order, and the first symbol can keep its name.
    /// So order every set the same way, for a symbol that's in several of them to get the same name from each.
    /// </summary>
    /// <remarks>
    /// A parameter of the member itself can be named by its callers, so it comes first. Then in order of declaration,
    /// since the set for a later declaration mostly adds to the set for an earlier one that's still in scope.
    /// </remarks>
    private static IEnumerable<ISymbol> InOrderOfPreferenceToKeepName(IEnumerable<ISymbol> symbols) =>
        symbols.OrderByDescending(s => s is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: not (MethodKind.AnonymousFunction or MethodKind.LocalFunction) } })
            .ThenBy(s => s.Locations.FirstOrDefault()?.SourceSpan.Start ?? -1);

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
        return GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.GetMethod, getAccessorBody, new SymbolKind[] { SymbolKind.Local, SymbolKind.Parameter, SymbolKind.TypeParameter, SymbolKind.RangeVariable })
            .Concat(GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.SetMethod, getAccessorBody, new SymbolKind[] { SymbolKind.Local, SymbolKind.TypeParameter, SymbolKind.RangeVariable }));
    }

    private static IEnumerable<ISymbol> GetCsSymbolsDeclaredByField(SemanticModel semanticModel, IFieldSymbol fieldSymbol)
    {
        return DeclarationWhereManyNotNull(fieldSymbol,
                (CSSyntax.BaseFieldDeclarationSyntax f) => f.Declaration.Variables.Select(v => v.Initializer?.Value))
            .SelectMany(i => semanticModel.LookupSymbols(i.SpanStart, fieldSymbol.ContainingType));
    }

    private static IEnumerable<IEnumerable<ISymbol>> GetCsSymbolsDeclaredByEvent(SemanticModel semanticModel, IEventSymbol propertySymbol)
    {
        var kinds = new SymbolKind[] { SymbolKind.Local, SymbolKind.TypeParameter, SymbolKind.RangeVariable };
        Func<CSSyntax.AccessorDeclarationSyntax, CS.CSharpSyntaxNode> getAccessorBody = (n) => (CS.CSharpSyntaxNode)n.ExpressionBody ?? n.Body;
        return GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.AddMethod, getAccessorBody, kinds)
            .Concat(GetCsSymbolsDeclaredByMethod(semanticModel, propertySymbol.RemoveMethod, getAccessorBody, kinds));
    }
}