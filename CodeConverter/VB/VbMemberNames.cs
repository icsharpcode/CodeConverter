namespace ICSharpCode.CodeConverter.VB;

/// <summary>
/// The name a C# member is declared under in VB, which is the name VB lookup finds it by (case-insensitively).
/// It differs from the C# name for an indexer, which VB declares as a default property.
/// </summary>
internal class VbMemberNames
{
    public const string DefaultIndexerName = "Item";

    private readonly Compilation _compilation;
    private readonly Dictionary<INamedTypeSymbol, string> _indexerNames = new(SymbolEqualityComparer.Default);

    public VbMemberNames(Compilation compilation)
    {
        _compilation = compilation;
    }

    /// <remarks>
    /// An explicit implementation of an indexer keeps "Item": its metadata name is qualified, and Implements does the binding.
    /// </remarks>
    public string Of(ISymbol member) =>
        member switch {
            IPropertySymbol { IsIndexer: true } indexer => IsNonExplicitIndexer(indexer) ? IndexerNameOf(indexer.ContainingType) : DefaultIndexerName,
            _ => member.MetadataName
        };

    public static bool IsNonExplicitIndexer(ISymbol member) =>
        member is IPropertySymbol { IsIndexer: true, ExplicitInterfaceImplementations.IsEmpty: true };

    /// <summary>
    /// The default properties of a VB type share one name, the name VB looks up a default property access by.
    /// <list type="bullet">
    /// <item>[IndexerName] sets it, as in C#.</item>
    /// <item>A VB Overrides must use the overridden name, whereas a C# override can have another metadata name (C# binds it with a MethodImpl),
    /// so a type with an overriding indexer takes the name of the indexer its override chain starts from.</item>
    /// </list>
    /// A type from another assembly, even a project referenced from this one, isn't converted with it and keeps its metadata names.
    /// </summary>
    /// <remarks>
    /// C# with errors can make the rules come back to the type they started from (an override of nothing, an unresolved base type);
    /// such a type keeps its own name.
    /// </remarks>
    private string IndexerNameOf(INamedTypeSymbol type)
    {
        if (_indexerNames.TryGetValue(type, out var name)) return name ?? OwnIndexerName(type);
        _indexerNames.Add(type, null);
        name = ChooseIndexerName(type);
        _indexerNames[type] = name;
        return name;
    }

    private string ChooseIndexerName(INamedTypeSymbol type)
    {
        var ownIndexers = OwnIndexers(type).ToArray();
        if (IsConverted(type) && OverriddenTypeOrNull(type, ownIndexers) is { } overriddenType) return IndexerNameOf(overriddenType);
        return OwnIndexerName(type);
    }

    private static IEnumerable<IPropertySymbol> OwnIndexers(INamedTypeSymbol type) =>
        type.GetMembers().Where(IsNonExplicitIndexer).Cast<IPropertySymbol>();

    private bool IsConverted(INamedTypeSymbol type) => SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, _compilation.Assembly);

    private static string OwnIndexerName(INamedTypeSymbol type) => OwnIndexers(type).FirstOrDefault()?.MetadataName ?? DefaultIndexerName;

    /// <returns>The type declaring the indexer that the type's overriding indexer's override chain starts from</returns>
    private static INamedTypeSymbol OverriddenTypeOrNull(INamedTypeSymbol type, IEnumerable<IPropertySymbol> ownIndexers)
    {
        if (ownIndexers.FirstOrDefault(i => i.IsOverride) is not { } overridden) return null;
        while (overridden.OverriddenProperty is { } next) overridden = next;
        return SymbolEqualityComparer.Default.Equals(overridden.ContainingType, type) ? null : overridden.ContainingType;
    }
}
