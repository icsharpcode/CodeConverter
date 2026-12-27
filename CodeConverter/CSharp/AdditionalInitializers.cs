using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions;

namespace ICSharpCode.CodeConverter.CSharp;

internal record struct Assignment(ExpressionSyntax Field, SyntaxKind AssignmentKind, ExpressionSyntax Initializer, bool PostAssignment = false);

internal class AdditionalInitializers
{
    private readonly bool _shouldAddInstanceConstructor;
    private readonly bool _shouldAddStaticConstructor;
    private readonly bool _isInitializeComponentCallImplicit;

    public AdditionalInitializers(VBSyntax.TypeBlockSyntax typeSyntax, INamedTypeSymbol namedTypeSybol,
        Compilation vbCompilation)
    {
        var (instanceConstructors, staticConstructors) = namedTypeSybol.GetDeclaredConstructorsInAllParts();
        var isBestPartToAddParameterlessConstructor = IsBestPartToAddParameterlessConstructor(typeSyntax, namedTypeSybol);
        _shouldAddInstanceConstructor = !instanceConstructors.Any() && isBestPartToAddParameterlessConstructor;
        _shouldAddStaticConstructor = !staticConstructors.Any() && isBestPartToAddParameterlessConstructor;
        IsBestPartToAddTypeInit = isBestPartToAddParameterlessConstructor;
        HasInstanceConstructorsOutsideThisPart = instanceConstructors.Any(c => c.DeclaringSyntaxReferences.Any(
            reference => !typeSyntax.OverlapsWith(reference)
        )) || !instanceConstructors.Any() && !isBestPartToAddParameterlessConstructor;
        var designerGeneratedInitializeComponentOrNull = namedTypeSybol.GetDesignerGeneratedInitializeComponentOrNull(vbCompilation);
        _isInitializeComponentCallImplicit = designerGeneratedInitializeComponentOrNull != null;
        DesignerGeneratedInitializeComponentOrNull =
            designerGeneratedInitializeComponentOrNull?.DeclaringSyntaxReferences.Any(r => !r.SyntaxTree.FilePath.IsTempFile()) == true
                ? designerGeneratedInitializeComponentOrNull
                : null;
        PartsOfType = namedTypeSybol.DeclaringSyntaxReferences.Select(r => r.GetSyntax().Parent).OfType<VBSyntax.TypeBlockSyntax>()
            .Select(t => (t, vbCompilation.GetSemanticModel(t.SyntaxTree))).ToArray();
        MovedMembers = GetMovedMembers().ToArray();
    }

    private IEnumerable<ISymbol> GetMovedMembers()
    {
        var hasMoved = false;
        foreach (var (type, semanticModel) in PartsOfType) {
            foreach (var (member, initializers) in type.Members.SelectMany(m => GetInitializers(m, semanticModel))) {
                if (member.IsStatic || !initializers.Any()) continue;
                // Setting a WithEvents property attaches its handlers, and an overriding property may already have been set by the base constructor
                var mustMove = member is IPropertySymbol { IsWithEvents: true } or IPropertySymbol { IsOverride: true, IsReadOnly: false } || !initializers.All(semanticModel.IsDefinitelyStatic);
                hasMoved |= mustMove;
                // A lambda that doesn't use the instance can stay, and may be converted to a method, which can't be assigned
                if (mustMove || hasMoved && initializers.First() is not VBSyntax.LambdaExpressionSyntax) yield return member;
            }
        }
    }

    private static IEnumerable<(ISymbol Member, IEnumerable<VBSyntax.ExpressionSyntax> Initializers)> GetInitializers(VBSyntax.StatementSyntax member, SemanticModel semanticModel) => member switch {
        VBSyntax.FieldDeclarationSyntax field => field.Declarators.SelectMany(d => d.Names.Select(n => (
            semanticModel.GetDeclaredSymbol(n),
            CommonConversions.GetInitializerToConvert(d.AsClause, d.Initializer).YieldNotNull()
                .Concat(n.ArrayBounds?.Arguments.Select(a => a.GetExpression()) ?? Array.Empty<VBSyntax.ExpressionSyntax>())
        ))),
        VBSyntax.PropertyStatementSyntax property => new[] {
            ((ISymbol)semanticModel.GetDeclaredSymbol(property), CommonConversions.GetInitializerToConvert(property.AsClause, property.Initializer).YieldNotNull())
        },
        _ => Array.Empty<(ISymbol, IEnumerable<VBSyntax.ExpressionSyntax>)>()
    };

    public (VBSyntax.TypeBlockSyntax Type, SemanticModel SemanticModel)[] PartsOfType { get; }
    public bool HasInstanceConstructorsOutsideThisPart { get; }
    public bool IsBestPartToAddTypeInit { get; }
    public IMethodSymbol DesignerGeneratedInitializeComponentOrNull { get; }

    /// <summary>
    /// VB runs initializers at the start of the constructor, in order over all parts of the type, so they can use the instance.
    /// C# can't do that on the declaration, so from the first one that has to move to the constructor, they all do.
    /// </summary>
    public IReadOnlyCollection<ISymbol> MovedMembers { get; }
    public Dictionary<ISymbol, ExpressionSyntax> MovedValuesInThisPart { get; } = new(SymbolEqualityComparer.Default);

    public List<Assignment> AdditionalStaticInitializers { get; } = new();
    public List<Assignment> AdditionalInstanceInitializers { get; } = new();

    public IReadOnlyCollection<MemberDeclarationSyntax> WithAdditionalInitializers(List<MemberDeclarationSyntax> convertedMembers, SyntaxToken parentTypeName)
    {
        var (rootInstanceConstructors, rootStaticConstructors) = convertedMembers.OfType<ConstructorDeclarationSyntax>()
            .Where(cds => !cds.Initializer.IsKind(SyntaxKind.ThisConstructorInitializer))
            .SplitOn(cds => cds.IsInStaticCsContext());

        convertedMembers = WithAdditionalInitializers(convertedMembers, parentTypeName, AdditionalInstanceInitializers, SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PublicKeyword)),
            rootInstanceConstructors, _shouldAddInstanceConstructor, _isInitializeComponentCallImplicit);

        convertedMembers = WithAdditionalInitializers(convertedMembers, parentTypeName,
            AdditionalStaticInitializers, SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.StaticKeyword)), rootStaticConstructors, _shouldAddStaticConstructor, false);

        return convertedMembers;
    }

    private static List<MemberDeclarationSyntax> WithAdditionalInitializers(List<MemberDeclarationSyntax> convertedMembers,
        SyntaxToken convertIdentifier, IReadOnlyCollection<Assignment> additionalInitializers,
        SyntaxTokenList modifiers, IEnumerable<ConstructorDeclarationSyntax> constructorsEnumerable, bool addConstructor, bool addedConstructorRequiresInitializeComponent)
    {
        if (!additionalInitializers.Any() && (!addConstructor || !addedConstructorRequiresInitializeComponent)) return convertedMembers;
        var constructors = new HashSet<ConstructorDeclarationSyntax>(constructorsEnumerable);

        if (addConstructor) {
            var statements = new List<StatementSyntax>();
            if (addedConstructorRequiresInitializeComponent) {
                statements.Add(SyntaxFactory.ExpressionStatement(SyntaxFactory.InvocationExpression(ValidSyntaxFactory.IdentifierName("InitializeComponent"))));
            }

            constructors.Add(SyntaxFactory.ConstructorDeclaration(convertIdentifier)
                .WithBody(SyntaxFactory.Block(statements.ToArray()))
                .WithModifiers(modifiers));
        }

        foreach (var constructor in constructors) {
            var newConstructor = WithAdditionalInitializers(constructor, additionalInitializers);
            ReplaceOrInsertBeforeFirstConstructor(convertedMembers, constructor, newConstructor);
        }

        return convertedMembers;
    }

    private static void ReplaceOrInsertBeforeFirstConstructor(List<MemberDeclarationSyntax> convertedMembers, ConstructorDeclarationSyntax constructor, ConstructorDeclarationSyntax newConstructor)
    {
        int existingIndex = convertedMembers.IndexOf(constructor);
        if (existingIndex > -1) {
            convertedMembers[existingIndex] = newConstructor;
        } else {
            int constructorIndex = convertedMembers.FindIndex(c => c is ConstructorDeclarationSyntax or MethodDeclarationSyntax);
            convertedMembers.Insert(constructorIndex > -1 ? constructorIndex : convertedMembers.Count, newConstructor);
        }
    }

    private static ConstructorDeclarationSyntax WithAdditionalInitializers(ConstructorDeclarationSyntax oldConstructor,
        IReadOnlyCollection<Assignment> additionalConstructorAssignments)
    {
        var preInitializerStatements = CreateAssignmentStatement(additionalConstructorAssignments.Where(x => !x.PostAssignment));
        var postInitializerStatements = CreateAssignmentStatement(additionalConstructorAssignments.Where(x => x.PostAssignment));
        var oldConstructorBody = oldConstructor.Body ?? SyntaxFactory.Block(SyntaxFactory.ExpressionStatement(oldConstructor.ExpressionBody.Expression));
        // Later statements in the constructor can raise the events of what InitializeComponent created
        int initializeComponentIndex = oldConstructorBody.Statements.IndexOf(IsInitializeComponentInvocation);
        int postInitializerIndex = initializeComponentIndex >= 0 ? initializeComponentIndex + 1 : oldConstructorBody.Statements.Count;
        var newConstructor = oldConstructor.WithBody(oldConstructorBody.WithStatements(
            oldConstructorBody.Statements.InsertRange(postInitializerIndex, postInitializerStatements).InsertRange(0, preInitializerStatements)));

        return newConstructor;
    }

    private static bool IsInitializeComponentInvocation(StatementSyntax statement) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax invocation } && invocation.Expression.ToString() is "InitializeComponent" or "this.InitializeComponent";

    private static List<ExpressionStatementSyntax> CreateAssignmentStatement(IEnumerable<Assignment> additionalConstructorAssignments)
    {
        return additionalConstructorAssignments.Select(assignment =>
            SyntaxFactory.ExpressionStatement(SyntaxFactory.AssignmentExpression(
                assignment.AssignmentKind, assignment.Field, assignment.Initializer))
        ).ToList();
    }

    private static bool IsBestPartToAddParameterlessConstructor(VBSyntax.TypeBlockSyntax typeSyntax, INamedTypeSymbol namedTypeSybol)
    {
        if (namedTypeSybol == null) return false;

        var bestPartToAddTo = namedTypeSybol.DeclaringSyntaxReferences
            .OrderByDescending(l => l.SyntaxTree.FilePath?.IsGeneratedFile() == false).ThenBy(l => l.GetSyntax() is VBSyntax.TypeBlockSyntax tbs && HasAttribute(tbs, "DesignerGenerated"))
            .First();
        return typeSyntax.OverlapsWith(bestPartToAddTo);
    }

    private static bool HasAttribute(VBSyntax.TypeBlockSyntax tbs, string attributeName)
    {
        return tbs.BlockStatement.AttributeLists.Any(list => list.Attributes.Any(a => a.Name.GetText().ToString().Contains(attributeName)));
    }
}