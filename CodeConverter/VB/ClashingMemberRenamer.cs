namespace ICSharpCode.CodeConverter.VB;

internal static class ClashingMemberRenamer
{
    /// <summary>
    /// Renames symbols in a CSharp project so that they don't clash on case within the same named scope, attempting to rename the least public ones first.
    /// This is because C# is case sensitive but VB is case insensitive.
    /// </summary>
    /// <remarks>
    /// Cases in different named scopes should be dealt with by <seealso cref="DocumentExtensions.ExpandAsync"/>.
    /// For names scoped within a type member, see <seealso cref="SemanticModelSymbolSetExtensions.GetNewNamesForCsLocalClashes"/>.
    /// </remarks>
    public static async Task<Project> RenameClashingSymbolsAsync(Project project, CancellationToken cancellationToken)
    {
        var compilation = await project.GetCompilationAsync(cancellationToken);
        var memberRenames = SymbolRenamer.GetNamespacesAndTypesInAssembly(project, compilation)
            .SelectMany(x => GetSymbolsWithNewNames(x, compilation));
        return await SymbolRenamer.PerformRenamesAsync(project, memberRenames.ToList(), cancellationToken);
    }

    private static IEnumerable<(ISymbol Original, string NewName)> GetSymbolsWithNewNames(INamespaceOrTypeSymbol containerSymbol, Compilation compilation)
    {
        var members = containerSymbol.GetMembers()
            .Where(m => m.Locations.Any(loc => loc.SourceTree != null && compilation.ContainsSyntaxTree(loc.SourceTree))).ToArray();
        var semanticModels = GetSemanticModels(containerSymbol, compilation).ToArray();
        var localRenames = semanticModels.SelectMany(semanticModel => members.SelectMany(semanticModel.GetNewNamesForCsLocalClashes));
        var initializerSymbolSets = semanticModels.SelectMany(semanticModel => members.OfType<IFieldSymbol>().Select(semanticModel.GetCsSymbolsInScopeOfInitializer));
        return localRenames.Concat(initializerSymbolSets.Concat(members.AsEnumerable().Yield()).SelectMany(GetUniqueNamesForSymbolSet));
    }

    private static IEnumerable<SemanticModel> GetSemanticModels(INamespaceOrTypeSymbol containerSymbol, Compilation compilation)
    {
        if (!(containerSymbol is ITypeSymbol)) return Enumerable.Empty<SemanticModel>();

        return containerSymbol.Locations.Select(loc => loc.SourceTree).Distinct()
            .Where(compilation.ContainsSyntaxTree)
            .Select(sourceTree => compilation.GetSemanticModel(sourceTree, true));
    }

    private static IEnumerable<(ISymbol Original, string NewName)> GetUniqueNamesForSymbolSet(IEnumerable<ISymbol> symbols) {
#pragma warning disable RS1024 // Compare symbols correctly - analyzer bug, I'm using a string not the default ambiguous comparer
        var membersByCaseInsensitiveName = symbols.ToLookup(SymbolRenamer.GetName, StringComparer.OrdinalIgnoreCase);
#pragma warning restore RS1024 // Compare symbols correctly
        var names = new HashSet<string>(membersByCaseInsensitiveName.Select(ms => ms.Key),
            StringComparer.OrdinalIgnoreCase);
        var symbolsWithNewNames = membersByCaseInsensitiveName.Where(ms => ms.Count() > 1)
            .SelectMany(symbolGroup => SymbolRenamer.GetSymbolsWithNewNames(symbolGroup.ToArray(), names, false));
        return symbolsWithNewNames;
    }
}