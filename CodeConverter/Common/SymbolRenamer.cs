using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Rename;

namespace ICSharpCode.CodeConverter.Common;

internal static class SymbolRenamer
{
    private static readonly NameGenerator NameGenerator = NameGenerator.Generic;

    public static IEnumerable<(ISymbol Original, string NewName)> GetSymbolsWithNewNames(
        IEnumerable<ISymbol> toRename, Func<string, bool> canUse, bool canKeepOne)
    {
        var symbolsWithNewNames = toRename.OrderByDescending(x => x.DeclaredAccessibility).ThenByDescending(x => x.Kind == SymbolKind.Parameter || x.Kind == SymbolKind.Property).Skip(canKeepOne ? 1 :0).Select(tr =>
        {
            return (Original: tr, NewName: GetNewName(tr, canUse));
        });
        return symbolsWithNewNames;
    }

    public static string GetNewName(ISymbol toRename, Func<string, bool> canUse) => NameGenerator.GenerateUniqueName(GetBaseForNewName(toRename), canUse);

    public static string GetName(ISymbol m) {
        if (m.CanBeReferencedByName)
            return m.Name;
        if (m.ExplicitInterfaceImplementations().Any())
            return m.Name.Split('.').Last();
        return m.Name;
    }

    public static async Task<Project> PerformRenamesAsync(Project project, IEnumerable<(ISymbol Original, string NewName)> symbolsWithNewNames, CancellationToken cancellationToken)
    {
        var solution = project.Solution;
        foreach (var (originalSymbol, newName) in symbolsWithNewNames.OrderByDescending(s => s.Original.DeclaringSyntaxReferences.Select(x => x.Span.End).Max())) {
            project = solution.GetProject(project.Id);
            var compilation = await project.GetCompilationAsync(cancellationToken);
            ISymbol currentDeclaration = SymbolFinder.FindSimilarSymbols(originalSymbol, compilation).FirstOrDefault();
            if (currentDeclaration == null)
                continue; //Must have already renamed this symbol for a different reason
            solution = await Renamer.RenameSymbolAsync(solution, currentDeclaration, new(), newName, cancellationToken);
        }

        return solution.GetProject(project.Id);
    }

    private static string GetBaseForNewName(ISymbol declaration)
    {
        string name = GetName(declaration);
        return declaration.Kind switch {
            SymbolKind.Method => name + "Method",
            SymbolKind.Property => name + "Prop",
            SymbolKind.NamedType => name + "Type",
            SymbolKind.Field => name + "Field",
            _ =>  declaration.Kind.ToString().ToLowerInvariant()[0] + name.Substring(0, 1).ToUpperInvariant() + name.Substring(1)
        };
    }

    public static IEnumerable<INamespaceOrTypeSymbol> GetNamespacesAndTypesInAssembly(Project project, Compilation compilation)
    {
        return compilation.GetAllNamespacesAndTypes()
            .Where(s => MayBeInThisAssembly(project, s));
    }

    private static bool MayBeInThisAssembly(Project project, INamespaceOrTypeSymbol s)
    {
        var containingAssembly = s.ContainingAssembly;
        // null assembly means it's shared between several
        return containingAssembly == null || containingAssembly.Name == project.AssemblyName;
    }

    public static IEnumerable<(ISymbol Original, string NewName)> GetSymbolsWithNewNames(IReadOnlyCollection<ISymbol> symbolGroup, HashSet<string> names, bool caseSensitive)
    {
        var canRename = symbolGroup.Where(s => s.IsDefinedInSource() && s.CanBeReferencedByName).ToArray();
        var specialSymbolUsingName = canRename.Length < symbolGroup.Count;
        var methodSymbols = canRename.OfType<IMethodSymbol>().ToArray();
        var canKeepOneNormalMemberName = !specialSymbolUsingName && !methodSymbols.Any();
        symbolGroup = canRename.Except(methodSymbols).ToArray();
        (ISymbol Original, string NewName)[] methodsWithNewNames = GetMethodSymbolsWithNewNames(methodSymbols.ToArray(), names, specialSymbolUsingName, caseSensitive);
        return GetSymbolsWithNewNames(symbolGroup, names.Add, canKeepOneNormalMemberName).Concat(methodsWithNewNames);
    }

    private static (ISymbol Original, string NewName)[] GetMethodSymbolsWithNewNames(IMethodSymbol[] methodSymbols,
        HashSet<string> names,
        bool specialSymbolUsingName, bool caseSensitive)
    {
        var stringComparer = caseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
#pragma warning disable RS1024 // Compare symbols correctly - analzyer bug, I'm intentionally using my own comparer, not the default ambiguous one
        var methodsBySignature = methodSymbols
            .ToLookup(m => m.GetUnqualifiedMethodSignature(caseSensitive))
            .Where(g => g.Count() > 1)
            .SelectMany(clashingMethodGroup =>
            {
                var thisMethodGroupNames = new HashSet<string>(stringComparer);
                var symbolsWithNewNames = GetSymbolsWithNewNames(clashingMethodGroup,
                    n => !names.Contains(n) && thisMethodGroupNames.Add(n),
                    !specialSymbolUsingName).ToArray();
                return symbolsWithNewNames;
            }).ToArray();
#pragma warning restore RS1024 // Compare symbols correctly

        foreach (var newMethodNames in methodsBySignature.Select(m => m.NewName))
        {
            names.Add(newMethodNames);
        }

        return methodsBySignature;
    }
}