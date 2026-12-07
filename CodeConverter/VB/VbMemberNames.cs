namespace ICSharpCode.CodeConverter.VB;

/// <summary>
/// The name a C# member is declared under in VB, which is the name VB lookup finds it by (case-insensitively).
/// It differs from the C# name for an indexer, which VB declares as a default property.
/// </summary>
internal class VbMemberNames
{
    public const string DefaultIndexerName = "Item";

    private readonly Dictionary<INamedTypeSymbol, string> _indexerNames = new(SymbolEqualityComparer.Default);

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
    /// [IndexerName] sets it, as in C#.
    /// </summary>
    private string IndexerNameOf(INamedTypeSymbol type)
    {
        if (!_indexerNames.TryGetValue(type, out var name)) {
            name = ChooseIndexerName(type);
            _indexerNames.Add(type, name);
        }
        return name;
    }

    private static string ChooseIndexerName(INamedTypeSymbol type) =>
        OwnIndexers(type).FirstOrDefault()?.MetadataName ?? DefaultIndexerName;

    private static IEnumerable<IPropertySymbol> OwnIndexers(INamedTypeSymbol type) =>
        type.GetMembers().Where(IsNonExplicitIndexer).Cast<IPropertySymbol>();
}
