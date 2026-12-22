
namespace ICSharpCode.CodeConverter.VB;

internal static class SemanticModelSymbolSetExtensions
{

    /// <summary>
    /// New names for the locals, parameters and range variables within <paramref name="member"/> that differ only by case from something they're in scope with.
    /// </summary>
    public static IEnumerable<(ISymbol Original, string NewName)> GetNewNamesForCsLocalClashes(this SemanticModel semanticModel, ISymbol member) =>
        GetBodies(member).Where(body => body.SyntaxTree == semanticModel.SyntaxTree).SelectMany(body => GetNewNamesForClashes(semanticModel, body, member));

    /// <summary>
    /// The symbols a field's initializer can see, which mustn't clash with each other.
    /// </summary>
    public static IEnumerable<ISymbol> GetCsSymbolsInScopeOfInitializer(this SemanticModel semanticModel, IFieldSymbol fieldSymbol)
    {
        return DeclarationWhereManyNotNull(fieldSymbol,
                (CSSyntax.BaseFieldDeclarationSyntax f) => f.Declaration.Variables.Select(v => v.Initializer?.Value))
            .Where(i => i.SyntaxTree == semanticModel.SyntaxTree)
            .SelectMany(i => semanticModel.LookupSymbols(i.SpanStart, fieldSymbol.ContainingType)).Append(fieldSymbol);
    }

    private static IEnumerable<CS.CSharpSyntaxNode> GetBodies(ISymbol member) =>
        member switch {
            IMethodSymbol => DeclarationWhereNotNull(member, (CSSyntax.BaseMethodDeclarationSyntax n) => (CS.CSharpSyntaxNode)n.ExpressionBody ?? n.Body),
            IPropertySymbol p => GetAccessorBodies(p.GetMethod, p.SetMethod),
            IEventSymbol e => GetAccessorBodies(e.AddMethod, e.RemoveMethod),
            _ => Enumerable.Empty<CS.CSharpSyntaxNode>()
        };

    private static IEnumerable<CS.CSharpSyntaxNode> GetAccessorBodies(params IMethodSymbol[] accessors) =>
        accessors.Where(a => a != null).SelectMany(a => DeclarationWhereNotNull(a, (CSSyntax.AccessorDeclarationSyntax n) => (CS.CSharpSyntaxNode)n.ExpressionBody ?? n.Body));

    /// <summary>
    /// Decides once for the whole <paramref name="body"/> which symbols keep their name, and gives each of the others a name nothing else there has.
    /// </summary>
    /// <remarks>
    /// <para>Finding the clashes starts from the declarations rather than from the syntax that makes a scope, because a local can be declared nearly anywhere an expression can be:
    /// "while (TryGet(out var i)) sum += i;", "o is string s", a catch filter, a lambda parameter, a query's range variable.
    /// Each has its own scoping rule, but of two symbols that are ever in scope together, one is in scope where the other is declared.
    /// So looking up the other spellings of each declared name at its declaration finds every clash, whatever syntax declared it.
    /// Only the spellings actually used are looked up, so a body without such names costs a single lookup.</para>
    /// <para>The member itself always keeps its name here: VB has a local named like the function, and renaming members is decided across the type.
    /// Then symbols are taken in order of who should keep their name - a parameter of the member can be named by its callers, then whichever is declared first -
    /// and one keeps its name unless something that clashes with it already has. So of every two clashing symbols at least one is renamed.</para>
    /// <para>A new name is different from every name in scope at the start of the body, every name declared within it and every other new name,
    /// so a renamed symbol can't clash with anything, including symbols it was never in scope with.</para>
    /// </remarks>
    private static IEnumerable<(ISymbol Original, string NewName)> GetNewNamesForClashes(SemanticModel semanticModel, CS.CSharpSyntaxNode body, ISymbol member)
    {
        var inScopeAtStart = semanticModel.LookupSymbols(body.SpanStart);
        var inScopeThroughout = inScopeAtStart.Where(IsLocalToMember).Append(member).ToArray();
        var declaredWithin = body.DescendantNodes().Select(n => (Node: n, Symbol: semanticModel.GetDeclaredSymbol(n)))
            .Where(d => d.Symbol != null && IsLocalToMember(d.Symbol)).ToArray();
#pragma warning disable RS1024 // Compare symbols correctly - analyzer bug, this compares strings
        var byName = inScopeThroughout.Concat(declaredWithin.Select(d => d.Symbol)).ToLookup(s => s.Name, StringComparer.OrdinalIgnoreCase);
#pragma warning restore RS1024

        var clashes = new Dictionary<ISymbol, HashSet<ISymbol>>(SymbolEqualityComparer.Default);
        void AddClash(ISymbol a, ISymbol b)
        {
            if (SymbolEqualityComparer.Default.Equals(a, b)) return;
            foreach (var (x, y) in new[] { (a, b), (b, a) }) {
                if (!clashes.TryGetValue(x, out var clashingWithX)) clashes[x] = clashingWithX = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                clashingWithX.Add(y);
            }
        }

        foreach (var symbol in inScopeThroughout) {
            foreach (var other in inScopeThroughout.Where(s => CaseInsensitiveComparison.Equals(s.Name, symbol.Name))) AddClash(symbol, other);
        }
        foreach (var (node, symbol) in declaredWithin) {
            if (CaseInsensitiveComparison.Equals(symbol.Name, member.Name)) AddClash(symbol, member);
            var otherSpellings = byName[symbol.Name].Select(s => s.Name).Distinct(StringComparer.Ordinal).Where(n => n != symbol.Name);
            foreach (var other in otherSpellings.SelectMany(n => semanticModel.LookupSymbols(node.SpanStart, name: n)).Where(IsLocalToMember)) AddClash(symbol, other);
        }
        if (!clashes.Any()) return Array.Empty<(ISymbol Original, string NewName)>();

        bool CanRename(ISymbol s) => !SymbolEqualityComparer.Default.Equals(s, member) && s.IsDefinedInSource() && s.CanBeReferencedByName && !s.IsImplicitlyDeclared;
        bool IsParameterOfMember(ISymbol s) => s is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: not (MethodKind.AnonymousFunction or MethodKind.LocalFunction) } };
        var inOrderOfPreferenceToKeepName = clashes.Keys.OrderByDescending(s => !CanRename(s)).ThenByDescending(IsParameterOfMember)
            .ThenBy(s => s.Locations.FirstOrDefault()?.SourceSpan.Start ?? -1);

        var takenNames = new HashSet<string>(inScopeAtStart.Select(s => s.Name).Concat(declaredWithin.Select(d => d.Symbol.Name)), StringComparer.OrdinalIgnoreCase);
        var keepName = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var newNames = new List<(ISymbol Original, string NewName)>();
        foreach (var symbol in inOrderOfPreferenceToKeepName) {
            if (!CanRename(symbol) || !clashes[symbol].Overlaps(keepName)) {
                keepName.Add(symbol);
            } else {
                newNames.Add((symbol, SymbolRenamer.GetNewName(symbol, takenNames.Add)));
            }
        }
        return newNames;
    }

    private static bool IsLocalToMember(ISymbol symbol) =>
        symbol.MatchesKind(SymbolKind.Local, SymbolKind.Parameter, SymbolKind.TypeParameter, SymbolKind.RangeVariable);

    private static IEnumerable<TResult> DeclarationWhereNotNull<TNode, TResult>(ISymbol symbol, Func<TNode, TResult> selectWhereNotNull)
    {
        return symbol.DeclaringSyntaxReferences.Select(d => d.GetSyntax()).OfType<TNode>().Select(selectWhereNotNull).Where(x => x != null);
    }

    private static IEnumerable<TResult> DeclarationWhereManyNotNull<TNode, TResult>(ISymbol symbol, Func<TNode, IEnumerable<TResult>> selectManyWhereNotNull)
    {
        return symbol.DeclaringSyntaxReferences.Select(d => d.GetSyntax()).OfType<TNode>().SelectMany(selectManyWhereNotNull).Where(x => x != null);
    }
}