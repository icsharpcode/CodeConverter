using ICSharpCode.CodeConverter.Util.FromRoslyn;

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
    private readonly Dictionary<INamedTypeSymbol, IReadOnlyCollection<string>> _defaultPropertyNames = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeParameterSymbol> _typeParametersInProgress = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<INamedTypeSymbol, ILookup<string, ISymbol>> _inheritedMembers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<INamedTypeSymbol, string> _nonDefaultIndexerNames = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<INamedTypeSymbol, IReadOnlyDictionary<ISymbol, string>> _renamedExplicitImplementations = new(SymbolEqualityComparer.Default);

    public VbMemberNames(Compilation compilation)
    {
        _compilation = compilation;
    }

    /// <remarks>
    /// An explicit implementation of an indexer keeps "Item": its metadata name is qualified, and Implements does the binding.
    /// </remarks>
    public string Of(ISymbol member) =>
        member switch {
            IPropertySymbol { IsIndexer: true } indexer when !IsNonExplicitIndexer(indexer) => DefaultIndexerName,
            IPropertySymbol { IsIndexer: true } indexer when IsBesideDefaultProperty(indexer) => NonDefaultIndexerNameOf(indexer.ContainingType),
            IPropertySymbol { IsIndexer: true } indexer => IndexerNameOf(indexer.ContainingType),
            _ => member.MetadataName
        };

    /// <summary>
    /// Whether a VB default property access on the receiver type, like <c>x(1)</c>, can reach the indexer: VB looks it up under the
    /// receiver type's default property name, which is the nearest default property up the class hierarchy, or for an interface
    /// the one its base interfaces declare, ambiguous when they disagree (BC30686).
    /// </summary>
    public bool IsReachedByDefaultAccess(IPropertySymbol indexer, ITypeSymbol receiverType)
    {
        if (!IsDefaultProperty(indexer)) return false;
        var defaultPropertyNames = DefaultPropertyNames(receiverType);
        return defaultPropertyNames.Count == 0
               || defaultPropertyNames.Count == 1 && CaseInsensitiveComparison.Equals(defaultPropertyNames.Single(), Of(indexer));
    }

    /// <summary>
    /// A VB default property with another name than one its type inherits gets a warning that it should be declared Shadows (BC40007).
    /// Shadows changes nothing else as long as no inherited member has that name: then it hides nothing, and Overloads isn't needed.
    /// </summary>
    public bool NeedsShadows(IPropertySymbol indexer)
    {
        if (!IsDefaultProperty(indexer)) return false;
        var type = indexer.ContainingType;
        if (OwnIndexers(type).Any(i => i.IsOverride)) return false;
        var name = Of(indexer);
        var inheritedDefaultPropertyNames = type.TypeKind == TypeKind.Interface ? type.Interfaces.SelectMany(DefaultPropertyNames)
            : type.BaseType is { } baseType ? DefaultPropertyNames(baseType)
            : Array.Empty<string>();
        return inheritedDefaultPropertyNames.Any(n => !CaseInsensitiveComparison.Equals(n, name)) && !InheritedMembersByName(type).Contains(name);
    }

    /// <summary>
    /// A private indexer is declared without Default, as VB doesn't allow a private default property.
    /// </summary>
    public static bool IsDefaultProperty(IPropertySymbol indexer) =>
        IsNonExplicitIndexer(indexer) && indexer.DeclaredAccessibility is not (Accessibility.Private or Accessibility.ProtectedAndInternal);

    /// <remarks>
    /// The name of an explicit implementation before <see cref="ExplicitImplementationNameOf"/> renames it, e.g. Item1 for IFoo.Item1.
    /// </remarks>
    public static string UndottedMemberName(string name) => name.Split('.').Last();

    /// <summary>
    /// An explicit implementation is declared as a private member, and a VB member hides every member that VB name lookup finds by its name
    /// (case-insensitively), its own type's and accessible inherited ones. So where another such member has its name, it gets a numbered
    /// name that none of them has, nor any name declared in its own body (BC30290).
    /// </summary>
    /// <remarks>
    /// Numbered per type, in source order, so that every document of the type (a partial type, or a type converted again) gets the same names.
    /// </remarks>
    public string ExplicitImplementationNameOf(ISymbol member)
    {
        var type = member.ContainingType;
        if (!_renamedExplicitImplementations.TryGetValue(type, out var renamed)) {
            renamed = RenameClashingExplicitImplementations(type);
            _renamedExplicitImplementations.Add(type, renamed);
        }
        return renamed.TryGetValue(member, out var name) ? name : UndottedNameOf(member);
    }

    private IReadOnlyDictionary<ISymbol, string> RenameClashingExplicitImplementations(INamedTypeSymbol type)
    {
        var ownMembers = type.GetMembers().Where(m => m is not IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor }).ToArray();
        var namesFoundByLookup = ownMembers.Select(UndottedNameOf).Concat(InheritedMembersByName(type).SelectMany(g => g.Select(_ => g.Key)))
            .ToLookup(n => n, CaseInsensitiveComparison.Comparer);
        var takenNames = new HashSet<string>(namesFoundByLookup.Select(g => g.Key), CaseInsensitiveComparison.Comparer);
        var renamed = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
        var explicitImplementations = ownMembers
            .Where(m => m.ExplicitInterfaceImplementations().Any() && m is not IMethodSymbol { AssociatedSymbol: not null })
            .OrderBy(m => m.Locations.FirstOrDefault()?.SourceTree?.FilePath, StringComparer.Ordinal)
            .ThenBy(m => m.Locations.FirstOrDefault()?.SourceSpan.Start);
        foreach (var member in explicitImplementations) {
            var name = UndottedNameOf(member);
            if (namesFoundByLookup[name].Count() < 2) continue;
            var namesInBody = new HashSet<string>(NamesInDeclaration(member), CaseInsensitiveComparison.Comparer);
            var uniqueName = NameGenerator.Generic.GenerateUniqueName(name, n => !takenNames.Contains(n) && !namesInBody.Contains(n));
            takenNames.Add(uniqueName);
            renamed.Add(member, uniqueName);
        }
        return renamed;
    }

    private static IEnumerable<string> NamesInDeclaration(ISymbol member) =>
        member.DeclaringSyntaxReferences.SelectMany(r => r.GetSyntax().DescendantTokens())
            .Where(t => t.RawKind == (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.IdentifierToken)
            .Select(t => t.ValueText);

    /// <remarks>
    /// An indexer goes by its VB name, so that an explicit implementation of one is told apart from the type's other indexers
    /// and gets a name of its own beside them, as a property can't overload a default property unless it's Default too (BC30361).
    /// </remarks>
    public string UndottedNameOf(ISymbol member) =>
        UndottedMemberName(member is IPropertySymbol { IsIndexer: true } ? Of(member) : member.Name);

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

    private IReadOnlyCollection<string> DefaultPropertyNames(ITypeSymbol type) =>
        type switch {
            INamedTypeSymbol namedType => DefaultPropertyNames(namedType),
            ITypeParameterSymbol typeParameter => DefaultPropertyNames(typeParameter),
            _ => Array.Empty<string>()
        };

    /// <remarks>
    /// Marked in progress first: C# with errors can have a cyclic base type.
    /// </remarks>
    private IReadOnlyCollection<string> DefaultPropertyNames(INamedTypeSymbol type)
    {
        if (_defaultPropertyNames.TryGetValue(type, out var names)) return names;
        _defaultPropertyNames.Add(type, Array.Empty<string>());
        names = OwnIndexers(type).Any(IsDefaultProperty) ? new[] { IndexerNameOf(type) }
            : type.TypeKind == TypeKind.Interface ? DistinctNames(type.Interfaces.SelectMany(DefaultPropertyNames))
            : type.BaseType is { } baseType ? DefaultPropertyNames(baseType)
            : Array.Empty<string>();
        _defaultPropertyNames[type] = names;
        return names;
    }

    private IReadOnlyCollection<string> DefaultPropertyNames(ITypeParameterSymbol typeParameter)
    {
        if (!_typeParametersInProgress.Add(typeParameter)) return Array.Empty<string>();
        var names = DistinctNames(typeParameter.ConstraintTypes.SelectMany(DefaultPropertyNames));
        _typeParametersInProgress.Remove(typeParameter);
        return names;
    }

    /// <summary>
    /// A property can't overload a default property unless it's Default too (BC30361), and a private indexer can't be,
    /// so beside a default property it gets a name of its own, which no other member of the type has or inherits.
    /// </summary>
    private bool IsBesideDefaultProperty(IPropertySymbol indexer) =>
        !IsDefaultProperty(indexer) && OwnIndexers(indexer.ContainingType).Any(IsDefaultProperty);

    private string NonDefaultIndexerNameOf(INamedTypeSymbol type)
    {
        if (!_nonDefaultIndexerNames.TryGetValue(type, out var name)) {
            var defaultPropertyName = IndexerNameOf(type);
            var takenNames = new HashSet<string>(type.GetMembers().Where(m => m is not IPropertySymbol { IsIndexer: true }).Select(m => UndottedMemberName(m.Name))
                .Append(defaultPropertyName).Concat(InheritedMembersByName(type).Select(g => g.Key)), CaseInsensitiveComparison.Comparer);
            name = NameGenerator.Generic.GenerateUniqueName(defaultPropertyName, n => !takenNames.Contains(n));
            _nonDefaultIndexerNames.Add(type, name);
        }
        return name;
    }

    /// <summary>
    /// The inherited members VB name lookup can find from inside the type, by their VB name: those accessible there,
    /// from its base classes, or for an interface from all its base interfaces.
    /// </summary>
    public ILookup<string, ISymbol> InheritedMembersByName(INamedTypeSymbol type)
    {
        if (!_inheritedMembers.TryGetValue(type, out var members)) {
            IEnumerable<INamedTypeSymbol> inheritedTypes = type.TypeKind == TypeKind.Interface ? type.AllInterfaces : type.GetBaseTypes();
            members = inheritedTypes.SelectMany(t => t.GetMembers())
                .Where(m => !m.IsImplicitlyDeclared && _compilation.IsSymbolAccessibleWithin(m, type))
                .ToLookup(Of, CaseInsensitiveComparison.Comparer);
            _inheritedMembers.Add(type, members);
        }
        return members;
    }

    private static IReadOnlyCollection<string> DistinctNames(IEnumerable<string> names) => names.Distinct(CaseInsensitiveComparison.Comparer).ToArray();

    private static IEnumerable<IPropertySymbol> OwnIndexers(INamedTypeSymbol type) =>
        type.GetMembers().Where(IsNonExplicitIndexer).Cast<IPropertySymbol>();

    private bool IsConverted(INamedTypeSymbol type) => IsConverted(type, _compilation);

    /// <returns>Whether the symbol is declared in the project being converted, as opposed to metadata or a referenced project</returns>
    public static bool IsConverted(ISymbol symbol, Compilation compilation) => SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly);

    private static string OwnIndexerName(INamedTypeSymbol type) => OwnIndexers(type).FirstOrDefault()?.MetadataName ?? DefaultIndexerName;

    /// <returns>The type declaring the indexer that the type's overriding indexer's override chain starts from</returns>
    private static INamedTypeSymbol OverriddenTypeOrNull(INamedTypeSymbol type, IEnumerable<IPropertySymbol> ownIndexers)
    {
        if (ownIndexers.FirstOrDefault(i => i.IsOverride) is not { } overridden) return null;
        while (overridden.OverriddenProperty is { } next) overridden = next;
        return SymbolEqualityComparer.Default.Equals(overridden.ContainingType, type) ? null : overridden.ContainingType;
    }
}
