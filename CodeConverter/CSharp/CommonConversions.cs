using System.Collections.Immutable;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using ICSharpCode.CodeConverter.Util.FromRoslyn;
using ICSharpCode.CodeConverter.CSharp.OnError;
using Microsoft.CodeAnalysis.Classification;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Simplification;
using static Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions;
using ArgumentListSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ArgumentListSyntax;
using ArrayRankSpecifierSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.ArrayRankSpecifierSyntax;
using ArrayTypeSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.ArrayTypeSyntax;
using ExpressionSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionSyntax;
using SyntaxKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;
using TypeSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.TypeSyntax;
using VariableDeclaratorSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.VariableDeclaratorSyntax;
using VisualBasicExtensions = Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions;
using CSSyntaxKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;

namespace ICSharpCode.CodeConverter.CSharp;

internal class CommonConversions
{
    private static readonly Type ExtensionAttributeType = typeof(ExtensionAttribute);
    public Document Document { get; }
    public SemanticModel SemanticModel { get; }
    public SyntaxGenerator CsSyntaxGenerator { get; }
    public Compilation Compilation { get; }
    public VisualBasicEqualityComparison VisualBasicEqualityComparison { get; }

    private readonly CSharpCompilation _csCompilation;
    private readonly ITypeContext _typeContext;
    private readonly Dictionary<INamedTypeSymbol, HashSet<string>> _namesAccessedThroughMyClass = new(SymbolEqualityComparer.Default);
    public WinformsConversions WinformsConversions { get; }

    public CommentConvertingVisitorWrapper TriviaConvertingExpressionVisitor { get; set; }
    public TypeConversionAnalyzer TypeConversionAnalyzer { get; }

    public CommonConversions(Document document, SemanticModel semanticModel,
        TypeConversionAnalyzer typeConversionAnalyzer, SyntaxGenerator csSyntaxGenerator,
        Compilation compilation,
        CSharpCompilation csCompilation, ITypeContext typeContext, VisualBasicEqualityComparison visualBasicEqualityComparison, ErrUsage errUsage)
    {
        ErrUsage = errUsage;
        TypeConversionAnalyzer = typeConversionAnalyzer;
        Document = document;
        SemanticModel = semanticModel;
        CsSyntaxGenerator = csSyntaxGenerator;
        Compilation = compilation;
        _csCompilation = csCompilation;
        _typeContext = typeContext;
        VisualBasicEqualityComparison = visualBasicEqualityComparison;
        WinformsConversions = new WinformsConversions(typeContext);
        KnownTypes = new KnownNamedTypes(semanticModel);
    }

    public KnownNamedTypes KnownTypes { get; }
    public ErrUsage ErrUsage { get; }

    public record VariablePair(CSSyntax.VariableDeclaratorSyntax CsVar, VBSyntax.ModifiedIdentifierSyntax VbVar);
    public record VariablesDeclaration(CSSyntax.VariableDeclarationSyntax Decl, ITypeSymbol Type, List<VariablePair> Variables);

    public async Task<(IReadOnlyCollection<VariablesDeclaration> Variables, IReadOnlyCollection<CSharpSyntaxNode> Methods)> SplitVariableDeclarationsAsync(
        VariableDeclaratorSyntax declarator, HashSet<ILocalSymbol> symbolsToSkip = null, bool preferExplicitType = false)
    {
        if (!IsField(declarator)) return await SplitVariableDeclarationsInCurrentScopeAsync(declarator, symbolsToSkip, preferExplicitType);

        // A field initializer has no statement to hoist into, so it gets its own scope, which ConvertEqualsValueClauseSyntaxAsync moves into a method
        _typeContext.PerScopeState.PushScope();
        try {
            return await SplitVariableDeclarationsInCurrentScopeAsync(declarator, symbolsToSkip, preferExplicitType);
        } finally {
            _typeContext.PerScopeState.PopScope();
        }
    }

    private static bool IsField(VariableDeclaratorSyntax declarator) => declarator.Parent.IsKind(SyntaxKind.FieldDeclaration);

    private async Task<(IReadOnlyCollection<VariablesDeclaration> Variables, IReadOnlyCollection<CSharpSyntaxNode> Methods)> SplitVariableDeclarationsInCurrentScopeAsync(
        VariableDeclaratorSyntax declarator, HashSet<ILocalSymbol> symbolsToSkip, bool preferExplicitType)
    {
        var vbInitValue = GetInitializerToConvert(declarator.AsClause, declarator.Initializer);
        var initializerOrMethodDecl = await vbInitValue.AcceptAsync<CSharpSyntaxNode>(TriviaConvertingExpressionVisitor);
        var vbInitializerTypeInfo = vbInitValue != null ? SemanticModel.GetTypeInfo(vbInitValue) : default(TypeInfo?);
        var vbInitializerType = vbInitValue != null ? vbInitializerTypeInfo.Value.Type : default(ITypeSymbol);

        bool requireExplicitTypeForAll = declarator.Names.Count > 1;
        IMethodSymbol initSymbol = null;
        if (vbInitValue != null) {
            TypeInfo expType = vbInitializerTypeInfo.Value;
            preferExplicitType |= ShouldPreferExplicitType(vbInitValue, expType.ConvertedType, out bool vbInitIsNothingLiteral);
            initSymbol = SemanticModel.GetSymbolInfo(vbInitValue).Symbol as IMethodSymbol;
            bool isAnonymousFunction = initSymbol?.IsAnonymousFunction() == true;
            requireExplicitTypeForAll |= vbInitIsNothingLiteral || isAnonymousFunction || expType.ConvertedType.IsArrayType(); // https://github.com/icsharpcode/CodeConverter/issues/962
        }

        var csVars = new Dictionary<string, VariablesDeclaration>();
        var csMethods = new List<CSharpSyntaxNode>();

        foreach (var name in declarator.Names) {

            var declaredSymbol = SemanticModel.GetDeclaredSymbol(name);
            if (symbolsToSkip?.Contains(declaredSymbol, SymbolEqualityComparer.IncludeNullability) == true) continue;
            var declaredSymbolType = declaredSymbol.GetSymbolType();
            var equalsValueClauseSyntax = await ConvertEqualsValueClauseSyntaxAsync(declarator, name, vbInitValue, declaredSymbolType, declaredSymbol, initializerOrMethodDecl);
            var v = SyntaxFactory.VariableDeclarator(ConvertIdentifier(name.Identifier), null, equalsValueClauseSyntax);
            string k = declaredSymbolType?.GetFullMetadataName() ?? name.ToString();//Use likely unique key if the type symbol isn't available

            if (csVars.TryGetValue(k, out var decl)) {
                decl.Variables.Add(new (CsVar: v, VbVar: name) );
                csVars[k] = decl with { Decl = decl.Decl.AddVariables(v) };
                continue;
            }

            if (initializerOrMethodDecl is null or ExpressionSyntax) {
                var variableDeclaration = CreateVariableDeclaration(preferExplicitType,
                    requireExplicitTypeForAll, vbInitializerType, declaredSymbolType, equalsValueClauseSyntax,
                    initSymbol, v);
                var variablePairs = new List<VariablePair> { new (CsVar: v, VbVar: name) };
                csVars[k] = new (variableDeclaration, declaredSymbolType, variablePairs);
            } else {
                csMethods.Add(initializerOrMethodDecl);
            }
        }

        return (csVars.Values, csMethods);
    }

    public bool ShouldPreferExplicitType(VBSyntax.ExpressionSyntax exp,
        ITypeSymbol expConvertedType,
        out bool isNothingLiteral)
    {
        var op = SemanticModel.GetExpressionOperation(exp);
        exp = op?.Syntax as VBSyntax.ExpressionSyntax;
        var vbInitConstantValue = exp != null ? SemanticModel.GetConstantValue(exp) : default;
        isNothingLiteral = vbInitConstantValue.HasValue && vbInitConstantValue.Value == null || exp is VBSyntax.LiteralExpressionSyntax les && les.IsKind(SyntaxKind.NothingLiteralExpression);
        bool shouldPreferExplicitType = expConvertedType != null && (expConvertedType.HasCsKeyword() || !expConvertedType.Equals(op.Type, SymbolEqualityComparer.IncludeNullability));
        return shouldPreferExplicitType;
    }

    private async Task<CSSyntax.EqualsValueClauseSyntax> ConvertEqualsValueClauseSyntaxAsync(
        VariableDeclaratorSyntax vbDeclarator, VBSyntax.ModifiedIdentifierSyntax vbName,
        VBSyntax.ExpressionSyntax vbInitValue,
        ITypeSymbol declaredSymbolType,
        ISymbol declaredSymbol, CSharpSyntaxNode initializerOrMethodDecl)
    {
        var csTypeSyntax = GetTypeSyntax(declaredSymbolType);

        bool isField = IsField(vbDeclarator);
        bool declaredConst = declaredSymbol is IFieldSymbol fieldSymbol && fieldSymbol.IsConst ||
                             declaredSymbol is ILocalSymbol localSymbol && localSymbol.IsConst;

        CSSyntax.EqualsValueClauseSyntax equalsValueClauseSyntax;
        if (await GetInitializerFromNameAndTypeAsync(declaredSymbolType, vbName, initializerOrMethodDecl) is ExpressionSyntax
            adjustedInitializerExpr)
        {
            var convertedInitializer = vbInitValue != null
                ? TypeConversionAnalyzer.AddExplicitConversion(vbInitValue, adjustedInitializerExpr, isConst: declaredConst)
                : adjustedInitializerExpr;

            equalsValueClauseSyntax = isField
                ? await ConvertMemberInitializerAsync(vbName, vbName.Identifier, declaredSymbol, convertedInitializer, csTypeSyntax)
                : SyntaxFactory.EqualsValueClause(convertedInitializer);
        }
        else if (isField || declaredSymbol != null && SemanticModel.IsDefinitelyAssignedBeforeRead(declaredSymbol, vbName))
        {
            equalsValueClauseSyntax = null;
        }
        else
        {
            // VB initializes variables to their default
            equalsValueClauseSyntax = SyntaxFactory.EqualsValueClause(SyntaxFactory.DefaultExpression(csTypeSyntax));
        }

        return equalsValueClauseSyntax;
    }

    public async Task<CSSyntax.EqualsValueClauseSyntax> ConvertPropertyInitializerAsync(VBSyntax.PropertyStatementSyntax node, TypeSyntax type)
    {
        if (GetInitializerToConvert(node.AsClause, node.Initializer) is not { } vbValue) return null;
        _typeContext.PerScopeState.PushScope();
        try {
            var value = TypeConversionAnalyzer.AddExplicitConversion(vbValue, await vbValue.AcceptAsync<ExpressionSyntax>(TriviaConvertingExpressionVisitor));
            return await ConvertMemberInitializerAsync(node, node.Identifier, SemanticModel.GetDeclaredSymbol(node), value, type);
        } finally {
            _typeContext.PerScopeState.PopScope();
        }
    }

    /// <summary>
    /// An initializer that moves to the constructor (see <see cref="AdditionalInitializers.MovedMembers"/>) goes in its own method
    /// if the constructor is in another part of the type, or has a parameter that would hide a member it uses.
    /// </summary>
    /// <returns>The initializer to leave on the declaration, or null if it has moved</returns>
    private async Task<CSSyntax.EqualsValueClauseSyntax> ConvertMemberInitializerAsync(VisualBasicSyntaxNode vbNode, SyntaxToken vbName, ISymbol member, ExpressionSyntax value, TypeSyntax type)
    {
        if (!_typeContext.Initializers.MovedMembers.Contains(member, SymbolEqualityComparer.Default)) {
            return SyntaxFactory.EqualsValueClause(await WithHoistedNodesInMethodAsync(vbNode, vbName, value, type, isStatic: true));
        }

        var needsMethod = _typeContext.Initializers.HasInstanceConstructorsOutsideThisPart ||
            value.DescendantNodesAndSelf().OfType<CSSyntax.IdentifierNameSyntax>().Any(id => IsConstructorParameter(member.ContainingType, id.Identifier.ValueText));
        value = await WithHoistedNodesInMethodAsync(vbNode, vbName, value, type, isStatic: false, needsMethod ? GetInitialValueFunctionName(member) : null);
        _typeContext.Initializers.MovedValuesInThisPart.Add(member, value.WithoutSourceMapping());
        return null;
    }

    public Assignment CreateMovedInitializer(ISymbol member)
    {
        if (!_typeContext.Initializers.MovedValuesInThisPart.TryGetValue(member, out var value)) {
            value = SyntaxFactory.InvocationExpression(ValidSyntaxFactory.IdentifierName(GetInitialValueFunctionName(member)));
        }
        var name = WithDeclarationName(default, member, member.Name);
        if (IsSetThroughMyClass(member)) name = GetMyClassIdentifier(SyntaxFactory.Identifier(name)).ValueText;
        ExpressionSyntax target = ValidSyntaxFactory.IdentifierName(name);
        if (IsConstructorParameter(member.ContainingType, name)) target = ValidSyntaxFactory.MemberAccess(SyntaxFactory.ThisExpression(), name);
        return new Assignment(target, CSSyntaxKind.SimpleAssignmentExpression, value);
    }

    private static bool IsConstructorParameter(INamedTypeSymbol type, string name) => type.InstanceConstructors.Any(c => c.Parameters.Any(p => p.Name == name));

    /// <summary>
    /// Temporaries for ByRef arguments (and their write-backs) need statements, which an initializer can't contain.
    /// A method keeps them together with the initializer whether it stays on the field or moves to the constructor.
    /// It must be static to be called from an initializer, and an instance method to read instance members from the constructor.
    /// </summary>
    private async Task<ExpressionSyntax> WithHoistedNodesInMethodAsync(VisualBasicSyntaxNode vbNode, SyntaxToken vbName, ExpressionSyntax initializer, TypeSyntax type, bool isStatic, string methodName = null)
    {
        if (methodName == null && !_typeContext.PerScopeState.HasHoistedNodes) return initializer;

        var body = await _typeContext.PerScopeState.CreateReturnBlockAsync(vbNode, initializer, type, SemanticModel);
        methodName ??= NameGenerator.CS.GetUniqueVariableNameInScope(SemanticModel, new HashSet<string>(), vbNode, GetInitializerMethodName(initializer, ConvertIdentifier(vbName).ValueText));
        _typeContext.PerScopeState.HoistToParent(new HoistedFunction(methodName, type, body, SyntaxFactory.ParameterList(), isStatic));
        return SyntaxFactory.InvocationExpression(ValidSyntaxFactory.IdentifierName(methodName));
    }

    private static string GetInitializerMethodName(ExpressionSyntax initializer, string fieldName)
    {
        // Names are qualified by the time they're converted, e.g. Me.Foo(...)
        return initializer is CSSyntax.InvocationExpressionSyntax { Expression: CSSyntax.MemberAccessExpressionSyntax { Name: var invokedName } }
            ? $"{invokedName.Identifier.ValueText}_{fieldName}"
            : "init" + fieldName.UppercaseFirstLetter();
    }

    /// <remarks>
    /// In CS we need to lift non-static initializers to the constructor. But for partial classes these can be in different files.
    /// Rather than re-architect to allow communication between files, we create an initializer function, and call it from the other part. So its name must only depend on the type's members.
    /// </remarks>
    private static string GetInitialValueFunctionName(ISymbol member)
    {
        var name = "initial" + member.Name.ToPascalCase();
        while (member.ContainingType.GetMembers(name).Any()) name += "Value";
        return name;
    }

    private CSSyntax.VariableDeclarationSyntax CreateVariableDeclaration(bool preferExplicitType,
        bool requireExplicitTypeForAll, ITypeSymbol vbInitializerType, ITypeSymbol declaredSymbolType,
        CSSyntax.EqualsValueClauseSyntax equalsValueClauseSyntax, IMethodSymbol initSymbol, CSSyntax.VariableDeclaratorSyntax v)
    {
        var requireExplicitType = requireExplicitTypeForAll ||
                                  vbInitializerType != null && !SymbolEqualityComparer.IncludeNullability.Equals(declaredSymbolType, vbInitializerType);
        bool useVar = equalsValueClauseSyntax != null && !preferExplicitType && !requireExplicitType;
        var typeSyntax = initSymbol?.IsAnonymousFunction() == true && !IsNamedDelegateOrExpressionOfOne(declaredSymbolType)
            ? GetFuncTypeSyntax(declaredSymbolType, initSymbol)
            : GetTypeSyntax(declaredSymbolType, useVar);
        return SyntaxFactory.VariableDeclaration(typeSyntax, SyntaxFactory.SingletonSeparatedList(v));
    }

    /// <summary>
    /// A lambda's own signature can differ from the declared delegate type, e.g. VB's relaxed delegate conversion allows <c>Dim a As Action(Of Integer) = Sub() ...</c>.
    /// Only VB's anonymous delegate types (which can't be named in C#) need replacing with an equivalent Action/Func.
    /// </summary>
    private bool IsNamedDelegateOrExpressionOfOne(ITypeSymbol declaredSymbolType)
    {
        return UnwrapLinqDelegateExpression(declaredSymbolType).IsDelegateReferencableByName();
    }

    /// <returns>The delegate type T for Expression(Of T), otherwise the type itself</returns>
    public ITypeSymbol UnwrapLinqDelegateExpression(ITypeSymbol type) =>
        IsLinqDelegateExpression(type) ? ((INamedTypeSymbol)type).TypeArguments.Single() : type;

    public TypeSyntax GetFuncTypeSyntax(ITypeSymbol declaredSymbolType, IMethodSymbol method)
    {
        var funcTypeSyntax = GetDelegateSyntax();
        if (!IsLinqDelegateExpression(declaredSymbolType)) return funcTypeSyntax;
        return (TypeSyntax)CsSyntaxGenerator.GenericName(nameof(Expression<object>), funcTypeSyntax);

        TypeSyntax GetDelegateSyntax()
        {
            var parameters = method.Parameters.Select(p => p.Type).ToArray();
            if (method.ReturnsVoid)
            {
                return parameters.Any()
                    ? (TypeSyntax) CsSyntaxGenerator.GenericName(nameof(Action), parameters)
                    : SyntaxFactory.ParseTypeName("Action");
            }

            parameters = parameters.Concat(new[] {method.ReturnType}).ToArray();
            return (TypeSyntax) CsSyntaxGenerator.GenericName(nameof(Func<object>), parameters);
        }
    }

    public TypeSyntax GetTypeSyntax(ITypeSymbol typeSymbol, bool useImplicitType = false)
    {
        if (useImplicitType || typeSymbol == null) return ValidSyntaxFactory.VarType;
        var syntax = (TypeSyntax)CsSyntaxGenerator.TypeExpression(typeSymbol);

        return WithDeclarationNameCasing(syntax, typeSymbol);
    }

    /// <summary>
    /// C# forbids tuple type syntax after <c>new</c> (CS8181), so a tuple type is named by its generic ValueTuple type there.
    /// </summary>
    public TypeSyntax GetValueTupleTypeSyntax(INamedTypeSymbol tupleType)
    {
        var typeArguments = tupleType.TupleUnderlyingType.TypeArguments.Select(t => GetTypeSyntax(t));
        var valueTupleName = SyntaxFactory.GenericName(SyntaxFactory.Identifier(nameof(ValueTuple)), SyntaxFactory.TypeArgumentList(SyntaxFactory.SeparatedList(typeArguments)));
        return SyntaxFactory.QualifiedName(GetFullyQualifiedNameSyntax(tupleType.ContainingNamespace), valueTupleName);
    }

    /// <summary>
    /// Semantic model merges the symbols, but the compiled form retains multiple namespaces, which (when referenced from C#) need to keep the correct casing.
    /// <seealso cref="DeclarationNodeVisitor.WithDeclarationNameCasingAsync(VBSyntax.NamespaceBlockSyntax, ISymbol)"/>
    /// <seealso cref="CommonConversions.WithDeclarationName(SyntaxToken, ISymbol, string)"/>
    /// </summary>
    private static TypeSyntax WithDeclarationNameCasing(TypeSyntax syntax, ITypeSymbol typeSymbol)
    {
        // The rest of the generated names are placeholders, e.g. var for an anonymous type, or the whole dotted name of an unresolved type
        var originalNames = typeSymbol.ToDisplayParts().Where(p => p.Symbol != null).Select(p => p.ToString().Trim('[', ']')).Where(CS.SyntaxFacts.IsValidIdentifier).ToList();

        return syntax.ReplaceTokens(syntax.DescendantTokens().Where(t => t.IsKind(CSSyntaxKind.IdentifierToken)), (oldName, _) => {
            var originalName = originalNames.FirstOrDefault(on => string.Equals(on, oldName.ValueText, StringComparison.Ordinal)) ??
                               originalNames.FirstOrDefault(on => string.Equals(on, oldName.ValueText, StringComparison.OrdinalIgnoreCase));
            return originalName != null ? CsEscapedIdentifier(originalName).WithTriviaFrom(oldName) : oldName;
        });
    }

    public static VBSyntax.ExpressionSyntax GetInitializerToConvert(VBSyntax.AsClauseSyntax asClause, VBSyntax.EqualsValueSyntax initializer) =>
        asClause is VBSyntax.AsNewClauseSyntax asNew ? asNew.NewExpression : initializer?.Value;

    /// <summary>The value and any array bounds</summary>
    public static IEnumerable<VBSyntax.ExpressionSyntax> GetInitializers(VariableDeclaratorSyntax declarator, VBSyntax.ModifiedIdentifierSyntax name) =>
        GetInitializerToConvert(declarator.AsClause, declarator.Initializer).YieldNotNull()
            .Concat(name.ArrayBounds?.Arguments.Select(a => a.GetExpression()) ?? Array.Empty<VBSyntax.ExpressionSyntax>());

    private async Task<CSharpSyntaxNode> GetInitializerFromNameAndTypeAsync(ITypeSymbol typeSymbol,
        VBSyntax.ModifiedIdentifierSyntax name, CSharpSyntaxNode initializer)
    {
        if (!name.Nullable.IsKind(SyntaxKind.None))
        {
            if (typeSymbol.IsArrayType())
            {
                initializer = null;
            }
        }

        var rankSpecifiers = await ConvertArrayRankSpecifierSyntaxesAsync(name.ArrayRankSpecifiers, name.ArrayBounds, false);
        if (rankSpecifiers.Count > 0)
        {
            var rankSpecifiersWithSizes = await ConvertArrayRankSpecifierSyntaxesAsync(name.ArrayRankSpecifiers, name.ArrayBounds);
            var arrayTypeSyntax = ((ArrayTypeSyntax)GetTypeSyntax(typeSymbol)).WithRankSpecifiers(rankSpecifiersWithSizes);
            if (rankSpecifiersWithSizes.SelectMany(ars => ars.Sizes).Any(e => !e.IsKind(CSSyntaxKind.OmittedArraySizeExpression))) {
                initializer = SyntaxFactory.ArrayCreationExpression(arrayTypeSyntax);
            } else if (initializer is CSSyntax.ImplicitArrayCreationExpressionSyntax iaces && iaces.Initializer != null) {
                initializer = SyntaxFactory.ArrayCreationExpression(arrayTypeSyntax, iaces.Initializer);
            }
        }

        return initializer;
    }

    public static ExpressionSyntax Literal(object o, string textForUser = null, ITypeSymbol convertedType = null) => LiteralConversions.GetLiteralExpression(o, textForUser, convertedType);

    public static SyntaxToken GetMyClassIdentifier(SyntaxToken csIdentifier) => SyntaxFactory.Identifier("MyClass" + csIdentifier.ValueText);

    public bool IsAccessedThroughMyClass(ISymbol symbol)
    {
        if (symbol?.HasVirtualDispatch() != true) return false;
        if (!_namesAccessedThroughMyClass.TryGetValue(symbol.ContainingType, out var names)) {
            names = GetNamesAccessedThroughMyClass(symbol.ContainingType);
            _namesAccessedThroughMyClass.Add(symbol.ContainingType, names);
        }
        return names.Contains(symbol.Name);
    }

    /// <remarks>Assigning a ReadOnly auto-property (in the constructor) sets its backing field</remarks>
    public bool IsSetThroughMyClass(ISymbol symbol) => symbol is IPropertySymbol { IsReadOnly: true } && IsAccessedThroughMyClass(symbol);

    /// <remarks>Using an auto-property's backing field (_Prop) skips virtual dispatch, just as MyClass.Prop does</remarks>
    private HashSet<string> GetNamesAccessedThroughMyClass(INamedTypeSymbol type)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var reference in type.DeclaringSyntaxReferences) {
            var semanticModel = reference.SyntaxTree == SemanticModel.SyntaxTree ? SemanticModel : SemanticModel.Compilation.GetSemanticModel(reference.SyntaxTree, true);
            foreach (var node in reference.GetSyntax().Parent.DescendantNodes()) {
                if (node is VBSyntax.MemberAccessExpressionSyntax { Expression: VBSyntax.MyClassExpressionSyntax } myClassAccess) {
                    names.Add(myClassAccess.Name.Identifier.ValueText);
                } else if (node is VBSyntax.IdentifierNameSyntax id && id.Identifier.ValueText.StartsWith("_", StringComparison.OrdinalIgnoreCase) &&
                           semanticModel.GetSymbolInfo(id).Symbol.GetVirtualAutoPropertyOrNull() is { } property) {
                    names.Add(property.Name);
                }
            }
        }
        return names;
    }

    public SyntaxToken ConvertIdentifier(SyntaxToken id, bool isAttribute = false, SourceTriviaMapKind sourceTriviaMapKind = SourceTriviaMapKind.All)
    {
        string text = id.ValueText;

        if (id.SyntaxTree == SemanticModel.SyntaxTree) {
            var idSymbol = SemanticModel.GetSymbolInfo(id.Parent).Symbol ?? SemanticModel.GetDeclaredSymbol(id.Parent);
            if (idSymbol != null && !String.IsNullOrWhiteSpace(idSymbol.Name)) {
                text = WithDeclarationName(id, idSymbol, text);
                var normalizedText = text.WithHalfWidthLatinCharacters();
                if (idSymbol.IsConstructor() && isAttribute) {
                    text = idSymbol.ContainingType.Name;
                    if (normalizedText.EndsWith("Attribute", StringComparison.OrdinalIgnoreCase))
                        text = text.Remove(text.Length - "Attribute".Length);
                } else if (idSymbol.IsKind(SymbolKind.Parameter) && idSymbol.ContainingSymbol.IsAccessorWithValueInCsharp() && ((idSymbol.IsImplicitlyDeclared && idSymbol.Name.WithHalfWidthLatinCharacters().Equals("value", StringComparison.OrdinalIgnoreCase)) || idSymbol.Equals(idSymbol.ContainingSymbol.GetParameters().FirstOrDefault(x => !x.IsImplicitlyDeclared), SymbolEqualityComparer.IncludeNullability))) {
                    // The case above is basically that if the symbol is a parameter, and the corresponding definition is a property set definition
                    // AND the first explicitly declared parameter is this symbol, we need to replace it with value.
                    text = "value";
                } else if (normalizedText.StartsWith("_", StringComparison.OrdinalIgnoreCase) && idSymbol is IFieldSymbol propertyFieldSymbol && propertyFieldSymbol.AssociatedSymbol?.IsKind(SymbolKind.Property) == true) {
                    // For virtual auto-properties, VB backing field _Prop maps to the C# MyClassProp backing property (bypasses virtual dispatch).
                    var propertyName = WithDeclarationName(id, propertyFieldSymbol.AssociatedSymbol, propertyFieldSymbol.AssociatedSymbol.Name);
                    text = propertyFieldSymbol.GetVirtualAutoPropertyOrNull() != null ? "MyClass" + propertyName : propertyName;
                } else if (normalizedText.EndsWith("Event", StringComparison.OrdinalIgnoreCase) && idSymbol is IFieldSymbol eventFieldSymbol && eventFieldSymbol.AssociatedSymbol?.IsKind(SymbolKind.Event) == true) {
                    text = eventFieldSymbol.AssociatedSymbol.Name;
                } else if (WinformsConversions.MayNeedToInlinePropertyAccess(id.Parent, idSymbol) && _typeContext.HandledEventsAnalysis.ShouldGeneratePropertyFor(idSymbol.Name)) {
                    // For C# Winforms designer, we need to use direct field access - see other usage of MayNeedToInlinePropertyAccess
                    text = "_" + text;
                }
            }
            var csId = CsEscapedIdentifier(text);
            return sourceTriviaMapKind == SourceTriviaMapKind.None ? csId : csId.WithSourceMappingFrom(id);
        }

        text = text.WithHalfWidthLatinCharacters();

        return CsEscapedIdentifier(text);
    }

    /// <summary>
    /// Semantic model merges the symbols, but the compiled form retains multiple namespaces, which (when referenced from C#) need to keep the correct casing.
    /// <seealso cref="DeclarationNodeVisitor.WithDeclarationNameCasingAsync(VBSyntax.NamespaceBlockSyntax, ISymbol)"/>
    /// <seealso cref="CommonConversions.WithDeclarationNameCasing(TypeSyntax, ITypeSymbol)"/>
    /// </summary>
    private static string WithDeclarationName(SyntaxToken id, ISymbol idSymbol, string text)
    {
        //This only renames references to interface member implementations for casing differences.
        //Interface member renaming is covered by emitting explicit interface implementations with a delegating
        //proxy property
        var baseClassSymbol = idSymbol.GetBaseSymbol(s => s.ContainingType.IsClassType());
        var baseSymbol = baseClassSymbol.GetBaseSymbol();
        var isInterfaceImplRef = baseSymbol.ContainingType.IsInterfaceType();
        var isDeclaration = isInterfaceImplRef || baseSymbol.Locations.Any(l => l.SourceSpan == id.Span);

        var isPartial = baseSymbol.IsPartialClassDefinition() || baseSymbol.IsPartialMethodDefinition() ||
                        baseSymbol.IsPartialMethodImplementation();

        if (isInterfaceImplRef) {
            return baseClassSymbol.NeedsExplicitInterfaceImplementation() ? baseClassSymbol.Name : baseSymbol.Name;
        }

        if (isPartial || !isDeclaration) {
            return baseSymbol.Name;
        }

        return text;
    }

    public static SyntaxToken CsEscapedIdentifier(string text)
    {
        if (!CS.SyntaxFacts.IsValidIdentifier(text)) {
            text = new string(text.Where(CS.SyntaxFacts.IsIdentifierPartCharacter).ToArray());
            if (!CS.SyntaxFacts.IsIdentifierStartCharacter(text[0])) text = "a" + text;
        }
        if (SyntaxFacts.GetKeywordKind(text) != CSSyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(text) != CSSyntaxKind.None) {
            return SyntaxFactory.VerbatimIdentifier(default, text, text, default); // Text has the @, ValueText doesn't
        }
        return SyntaxFactory.Identifier(text);
    }

    public SyntaxTokenList ConvertModifiers(SyntaxNode node, IReadOnlyCollection<SyntaxToken> modifiers,
        TokenContext context = TokenContext.Global, bool isVariableOrConst = false, params CSSyntaxKind[] extraCsModifierKinds)
    {
        ISymbol declaredSymbol = SemanticModel.GetDeclaredSymbol(node);
        var declaredAccessibility = declaredSymbol?.DeclaredAccessibility ?? Accessibility.NotApplicable;
        modifiers = modifiers.Where(m =>
            !m.IsKind(SyntaxKind.OverloadsKeyword) || RequiresNewKeyword(declaredSymbol) != false).ToList();
        var contextsWithIdenticalDefaults = new[] { TokenContext.Global, TokenContext.Local, TokenContext.InterfaceOrModule, TokenContext.MemberInInterface };
        bool isPartial = declaredSymbol.IsPartialClassDefinition() || declaredSymbol.IsPartialMethodDefinition() || declaredSymbol.IsPartialMethodImplementation();
        bool implicitVisibility = ContextHasIdenticalDefaults(context, contextsWithIdenticalDefaults, declaredSymbol)
                                  || isVariableOrConst || declaredSymbol.IsStaticConstructor();
        if (implicitVisibility && !isPartial) declaredAccessibility = Accessibility.NotApplicable;
        var modifierSyntaxs = ConvertModifiersCore(declaredAccessibility, modifiers, context)
            .Concat(extraCsModifierKinds.Select(SyntaxFactory.Token))
            .Where(t => !t.IsKind(CSSyntaxKind.None))
            .OrderBy(m => m.IsKind(CSSyntaxKind.PartialKeyword));
        return SyntaxFactory.TokenList(modifierSyntaxs);
    }

    private static bool? RequiresNewKeyword(ISymbol declaredSymbol)
    {
        if (declaredSymbol.IsOverride) return false;
        if (declaredSymbol is IPropertySymbol || declaredSymbol is IMethodSymbol) {
            var methodSignature = declaredSymbol.GetUnqualifiedMethodOrPropertySignature(true);
            return declaredSymbol.ContainingType.FollowProperty(s => s.BaseType).Skip(1).Any(t => t.GetMembers()
                .Any(s => s.Name == declaredSymbol.Name && (s is IPropertySymbol || s is IMethodSymbol) && s.GetUnqualifiedMethodOrPropertySignature(true) == methodSignature));
        }
        return null;
    }

    private static bool ContextHasIdenticalDefaults(TokenContext context, TokenContext[] contextsWithIdenticalDefaults, ISymbol declaredSymbol)
    {
        if (!contextsWithIdenticalDefaults.Contains(context)) {
            return false;
        }

        return declaredSymbol == null || !declaredSymbol.IsType() || declaredSymbol.ContainingType == null;
    }

    private static SyntaxToken? ConvertModifier(SyntaxToken m)
    {
        SyntaxKind vbSyntaxKind = VisualBasicExtensions.Kind(m);
        switch (vbSyntaxKind) {
            case SyntaxKind.DateKeyword:
                return SyntaxFactory.Identifier("DateTime");
        }
        var token = vbSyntaxKind.ConvertToken();
        return token == CSSyntaxKind.None ? null : new SyntaxToken?(SyntaxFactory.Token(token));
    }

    private static IEnumerable<SyntaxToken> ConvertModifiersCore(Accessibility declaredAccessibility,
        IEnumerable<SyntaxToken> modifiers, TokenContext context)
    {
        var remainingModifiers = modifiers.ToList();
        if (declaredAccessibility != Accessibility.NotApplicable) {
            remainingModifiers = remainingModifiers.Where(m => !m.IsVbVisibility(false, false)).ToList();
            foreach (var visibilitySyntaxKind in CsSyntaxAccessibilityKindForContext(declaredAccessibility)) {
                yield return SyntaxFactory.Token(visibilitySyntaxKind);
            }
        }

        foreach (var token in remainingModifiers.Where(m => !IgnoreInContext(m))) {
            var m = ConvertModifier(token);
            if (m.HasValue) yield return m.Value;
        }
        if (context == TokenContext.MemberInModule &&
            !remainingModifiers.Any(a => a.IsKind(SyntaxKind.ConstKeyword)))
            yield return SyntaxFactory.Token(CSSyntaxKind.StaticKeyword);
    }

    private static IEnumerable<CSSyntaxKind> CsSyntaxAccessibilityKindForContext(Accessibility declaredAccessibility)
    {
        return CsSyntaxAccessibilityKind(declaredAccessibility);
    }

    private static IEnumerable<CSSyntaxKind> CsSyntaxAccessibilityKind(Accessibility declaredAccessibility)
    {
        switch (declaredAccessibility) {
            case Accessibility.Private:
                return new[] { CSSyntaxKind.PrivateKeyword };
            case Accessibility.Protected:
                return new[] { CSSyntaxKind.ProtectedKeyword };
            case Accessibility.Internal:
                return new[] { CSSyntaxKind.InternalKeyword };
            case Accessibility.ProtectedOrInternal:
                return new[] { CSSyntaxKind.ProtectedKeyword, CSSyntaxKind.InternalKeyword };
            case Accessibility.Public:
                return new[] { CSSyntaxKind.PublicKeyword };
            case Accessibility.ProtectedAndInternal:
            case Accessibility.NotApplicable:
            default:
                throw new ArgumentOutOfRangeException(nameof(declaredAccessibility), declaredAccessibility, null);
        }
    }

    private static bool IgnoreInContext(SyntaxToken m)
    {
        switch (VisualBasicExtensions.Kind(m)) {
            case SyntaxKind.OptionalKeyword:
            case SyntaxKind.ByValKeyword:
            case SyntaxKind.IteratorKeyword:
            case SyntaxKind.DimKeyword:
            case SyntaxKind.StaticKeyword:
                return true;
            default:
                return false;
        }
    }

    public static bool IsConversionOperator(SyntaxToken token)
    {
        bool isConvOp= token.IsKind(CSSyntaxKind.ExplicitKeyword, CSSyntaxKind.ImplicitKeyword)
                       ||token.IsKind(SyntaxKind.NarrowingKeyword, SyntaxKind.WideningKeyword);
        return isConvOp;
    }

    internal async Task<SyntaxList<ArrayRankSpecifierSyntax>> ConvertArrayRankSpecifierSyntaxesAsync(
        SyntaxList<VBSyntax.ArrayRankSpecifierSyntax> arrayRankSpecifierSyntaxs,
        ArgumentListSyntax nodeArrayBounds, bool withSizes = true)
    {
        var bounds = SyntaxFactory.List(await arrayRankSpecifierSyntaxs.SelectAsync(async r => await r.AcceptAsync<ArrayRankSpecifierSyntax>(TriviaConvertingExpressionVisitor)));

        if (nodeArrayBounds != null) {
            ArrayRankSpecifierSyntax arrayRankSpecifierSyntax = await ConvertArrayBoundsAsync(nodeArrayBounds, withSizes);
            bounds = bounds.Insert(0, arrayRankSpecifierSyntax);
        }

        return bounds;
    }

    public async Task<ArrayRankSpecifierSyntax> ConvertArrayBoundsAsync(ArgumentListSyntax nodeArrayBounds, bool withSizes = true)
    {
        SeparatedSyntaxList<VBSyntax.ArgumentSyntax> arguments = nodeArrayBounds.Arguments;
        var sizesSpecified = arguments.Any(a => !a.IsOmitted);
        var rank = arguments.Count;
        if (!sizesSpecified) rank += 1;

        var convertedArrayBounds = withSizes && sizesSpecified ? await ConvertArrayBoundsAsync(arguments)
            : Enumerable.Repeat(SyntaxFactory.OmittedArraySizeExpression(), rank);
        var arrayRankSpecifierSyntax = SyntaxFactory.ArrayRankSpecifier(
            SyntaxFactory.SeparatedList(
                convertedArrayBounds));
        return arrayRankSpecifierSyntax;
    }

    private async Task<IEnumerable<ExpressionSyntax>> ConvertArrayBoundsAsync(SeparatedSyntaxList<VBSyntax.ArgumentSyntax> arguments)
    {
        return await arguments.SelectAsync(async a => {
            VBSyntax.ExpressionSyntax upperBoundExpression = a is VBSyntax.SimpleArgumentSyntax sas ? sas.Expression
                : a is VBSyntax.RangeArgumentSyntax ras ? ras.UpperBound
                : throw new ArgumentOutOfRangeException(nameof(a), a, null);
            return await IncreaseArrayUpperBoundExpressionAsync(upperBoundExpression);
        });
    }

    /// <summary>
    /// VB converts the upper bound to Integer (e.g. rounding a Double) before adding one to get the length
    /// </summary>
    private async Task<ExpressionSyntax> IncreaseArrayUpperBoundExpressionAsync(VBSyntax.ExpressionSyntax expr)
    {
        var op = SemanticModel.GetOperation(expr);
        var constant = op.ConstantValue;
        if (constant.HasValue && constant.Value is int)
            return SyntaxFactory.LiteralExpression(CSSyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal((int)constant.Value + 1));

        var convertedExpression = TypeConversionAnalyzer.AddExplicitConversion(expr, await expr.AcceptAsync<ExpressionSyntax>(TriviaConvertingExpressionVisitor));
        if (convertedExpression is CSSyntax.LiteralExpressionSyntax { Token.Value: int convertedConstant }) {
            return SyntaxFactory.LiteralExpression(CSSyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(convertedConstant + 1));
        }

        if (op is IBinaryOperation bOp && bOp.OperatorKind == BinaryOperatorKind.Subtract &&
            bOp.RightOperand.ConstantValue.HasValue && bOp.RightOperand.ConstantValue.Value is int subtractedVal && subtractedVal == 1
            && convertedExpression.SkipIntoParens() is CSSyntax.BinaryExpressionSyntax bExp && bExp.IsKind(CSSyntaxKind.SubtractExpression))
            return bExp.Left;

        // The simplifier removes these parentheses where they're redundant
        return SyntaxFactory.BinaryExpression(CSSyntaxKind.AddExpression,
            convertedExpression.AddParens(), SyntaxFactory.LiteralExpression(CSSyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(1)));
    }

    public async Task<SyntaxList<CSSyntax.AttributeListSyntax>> ConvertAttributesAsync(SyntaxList<VBSyntax.AttributeListSyntax> attributeListSyntaxs)
    {
        return SyntaxFactory.List(await attributeListSyntaxs.SelectManyAsync(ConvertAttributeAsync));
    }

    public async Task<IEnumerable<CSSyntax.AttributeListSyntax>> ConvertAttributeAsync(VBSyntax.AttributeListSyntax attributeList)
    {
        // These attributes' semantic effects are expressed differently in CSharp.
        return await attributeList.Attributes.Where(a => !IsExtensionAttribute(a) && !IsOutAttribute(a))
            .SelectAsync(async a => await a.AcceptAsync<CSSyntax.AttributeListSyntax>(TriviaConvertingExpressionVisitor));
    }

    public static CSSyntax.AttributeArgumentListSyntax CreateAttributeArgumentList(params CSSyntax.AttributeArgumentSyntax[] attributeArgumentSyntaxs)
    {
        return SyntaxFactory.AttributeArgumentList(SyntaxFactory.SeparatedList(attributeArgumentSyntaxs));
    }

    public static CSSyntax.LocalDeclarationStatementSyntax CreateLocalVariableDeclarationAndAssignment(string variableName, ExpressionSyntax initValue, TypeSyntax optionalType = null)
    {
        return SyntaxFactory.LocalDeclarationStatement(CreateVariableDeclarationAndAssignment(variableName, initValue, optionalType));
    }

    public static CSSyntax.VariableDeclarationSyntax CreateVariableDeclarationAndAssignment(string variableName,
        ExpressionSyntax initValue, TypeSyntax explicitType = null)
    {
        explicitType ??= ValidSyntaxFactory.VarType;
        CSSyntax.VariableDeclaratorSyntax variableDeclaratorSyntax = CreateVariableDeclarator(variableName, initValue);
        var variableDeclarationSyntax = SyntaxFactory.VariableDeclaration(
            explicitType,
            SyntaxFactory.SingletonSeparatedList(variableDeclaratorSyntax));
        return variableDeclarationSyntax;
    }

    public static CSSyntax.VariableDeclaratorSyntax CreateVariableDeclarator(string variableName, ExpressionSyntax initValue)
    {
        var variableDeclaratorSyntax = SyntaxFactory.VariableDeclarator(
            CsEscapedIdentifier(variableName), null,
            initValue is not null ? SyntaxFactory.EqualsValueClause(initValue) : null);
        return variableDeclaratorSyntax;
    }

    public async Task<(string, ExpressionSyntax extraArg)> GetParameterizedPropertyAccessMethodAsync(IOperation operation)
    {
        if (operation is IPropertyReferenceOperation pro && pro.Arguments.Any() &&
            !VisualBasicExtensions.IsDefault(pro.Property)) {
            var isSetter = pro.Parent.Kind == OperationKind.SimpleAssignment && pro.Parent.ChildOperations.First() == pro;
            var extraArg = isSetter
                ? await GetParameterizedSetterArgAsync(operation)
                : null;
            return (isSetter ? pro.Property.SetMethod.Name : pro.Property.GetMethod.Name, extraArg);
        }

        return (null, null);
    }

    /// <summary>
    /// A parameterized property's setter takes the value after the index parameters.
    /// When an index argument is named, or an optional one is left out, the value must be named too, since a positional argument can't follow them.
    /// </summary>
    /// <summary>
    /// A setter's value comes after its optional parameters, so where the getter's call leaves any out, or names its arguments, the value is named
    /// (else it would fill an optional parameter, or follow a named argument out of position, CS8323).
    /// A setter converted from this source names it value, as a C# setter's is; one in a referenced assembly keeps its own name.
    /// </summary>
    public static CSSyntax.ArgumentListSyntax AddSetterValueArgument(CSSyntax.ArgumentListSyntax indexArgs, IPropertySymbol property, ExpressionSyntax value)
    {
        var valueArg = SyntaxFactory.Argument(value);
        var mustNameValue = indexArgs.Arguments.Count != property.GetParameters().Length ||
                            indexArgs.Arguments.Any(t => t.NameColon != null);
        if (mustNameValue) {
            var valueName = property.SetMethod is { Parameters: { Length: > 0 } setterParameters } setMethod && !setMethod.Locations.Any(l => l.IsInSource)
                ? CsEscapedIdentifier(setterParameters.Last().Name).Text
                : "value";
            valueArg = valueArg.WithNameColon(SyntaxFactory.NameColon(ValidSyntaxFactory.IdentifierName(valueName)));
        }

        return indexArgs.WithArguments(indexArgs.Arguments.Add(valueArg));
    }

    private async Task<ExpressionSyntax> GetParameterizedSetterArgAsync(IOperation operation)
    {
        var vbNode = (VBSyntax.ExpressionSyntax) operation.Parent.Syntax.ChildNodes().ElementAt(1);
        var csNode = await vbNode.AcceptAsync<ExpressionSyntax>(TriviaConvertingExpressionVisitor);
        return TypeConversionAnalyzer.AddExplicitConversion(vbNode, csNode, forceTargetType: operation.Type);
    }

    public CSSyntax.IdentifierNameSyntax GetRetVariableNameOrNull(VBSyntax.MethodBlockBaseSyntax node)
    {
        if (!node.MustReturn()) return null;
        var methodSymbol = node switch {
            VBSyntax.MethodBlockSyntax mb => SemanticModel.GetDeclaredSymbol(mb.SubOrFunctionStatement),
            VBSyntax.AccessorBlockSyntax ab => SemanticModel.GetDeclaredSymbol(ab.AccessorStatement),
            _ => SemanticModel.GetDeclaredSymbol(node)
        } as IMethodSymbol;
        if (methodSymbol?.ReturnsVoidOrAsyncTask() == true) {
            return null;
        }
            

        bool assignsToMethodNameVariable = false;

        if (!node.Statements.IsEmpty()) {
            string methodName = GetMethodBlockBaseIdentifierForImplicitReturn(node).ValueText ?? "";
            Func<ISymbol, bool> equalsMethodName = s => s.IsKind(SymbolKind.Local) && s.Name.Equals(methodName, StringComparison.OrdinalIgnoreCase);
            var flow = SemanticModel.AnalyzeDataFlow(node.Statements.First(), node.Statements.Last());

            if (flow.Succeeded) {
                assignsToMethodNameVariable = flow.ReadInsideSafe().Any(equalsMethodName) || flow.WrittenInside.Any(equalsMethodName);
            }
        }

        CSSyntax.IdentifierNameSyntax csReturnVariable = null;

        if (assignsToMethodNameVariable) {
            // In VB, assigning to the method name implicitly creates a variable that is returned when the method exits
            var csReturnVariableName =
                ConvertIdentifier(GetMethodBlockBaseIdentifierForImplicitReturn(node)).ValueText + "Ret";
            csReturnVariable = ValidSyntaxFactory.IdentifierName(csReturnVariableName);
        }

        return csReturnVariable;
    }

    public static SyntaxToken GetMethodBlockBaseIdentifierForImplicitReturn(SyntaxNode vbMethodBlock)
    {
        if (vbMethodBlock.Parent is VBSyntax.PropertyBlockSyntax pb) {
            return pb.PropertyStatement.Identifier;
        }

        if (vbMethodBlock is VBSyntax.MethodBlockSyntax mb) {
            return mb.SubOrFunctionStatement.Identifier;
        }

        throw new NotImplementedException("MethodBlockBaseIdentifier " + VisualBasicExtensions.Kind(vbMethodBlock));
    }

    public static bool IsDefaultIndexer(SyntaxNode node)
    {
        return node is VBSyntax.PropertyStatementSyntax pss && pss.Modifiers.Any(m => m.IsKind(SyntaxKind.DefaultKeyword));
    }


    public bool HasExtensionAttribute(VBSyntax.AttributeListSyntax a)
    {
        return a.Attributes.Any(IsExtensionAttribute);
    }

    public bool HasOutAttribute(VBSyntax.AttributeListSyntax a)
    {
        return a.Attributes.Any(IsOutAttribute);
    }

    public bool IsExtensionAttribute(VBSyntax.AttributeSyntax a)
    {
        if (a.SyntaxTree != SemanticModel.SyntaxTree)
            return AttributeNameMatches(a, "Extension");
        return (SemanticModel.GetTypeInfo(a).ConvertedType?.GetFullMetadataName())
            ?.Equals(ExtensionAttributeType.FullName, StringComparison.Ordinal) == true;
    }

    public bool IsOutAttribute(VBSyntax.AttributeSyntax a)
    {
        if (a.SyntaxTree != SemanticModel.SyntaxTree)
            return AttributeNameMatches(a, "Out");
        return SemanticModel.GetTypeInfo(a).ConvertedType.IsOutAttribute();
    }

    // SemanticModel.GetTypeInfo throws when the node is not in its syntax tree; fall back to name matching.
    private static bool AttributeNameMatches(VBSyntax.AttributeSyntax a, string shortName)
    {
        var name = a.Name.ToString();
        return name.Equals(shortName, StringComparison.Ordinal) ||
               name.Equals(shortName + "Attribute", StringComparison.Ordinal) ||
               name.EndsWith("." + shortName, StringComparison.Ordinal) ||
               name.EndsWith("." + shortName + "Attribute", StringComparison.Ordinal);
    }

    public ISymbol GetCsOriginalSymbolOrNull(ISymbol symbol)
    {
        if (symbol == null) return null;
        symbol = symbol.OriginalDefinition;
        // Construct throws an exception if ConstructedFrom differs from it, so let's use ConstructedFrom directly
        var symbolToFind = symbol is IMethodSymbol m ? m.ConstructedFrom : symbol;
        // This no longer works for private members: https://github.com/dotnet/roslyn/issues/72369#issuecomment-1975066163
        var similarSymbol = SymbolFinder.FindSimilarSymbols(symbolToFind, _csCompilation).FirstOrDefault();
        return similarSymbol;
    }

    public static ExpressionSyntax ThrowawayParameters(ExpressionSyntax invocable, int paramCount)
    {
        var parameters = CreateThrowawayParameterList(paramCount);
        return SyntaxFactory.ParenthesizedLambdaExpression(parameters, SyntaxFactory.InvocationExpression(invocable));
    }

    /// <summary>
    /// Parameters named _, __, ___, etc. for when VB allows the parameters of a delegate to be omitted, but C# requires them to be declared
    /// </summary>
    public static CSSyntax.ParameterListSyntax CreateThrowawayParameterList(int paramCount)
    {
        var names = Enumerable.Range(1, paramCount).Select(i => new string('_', i));
        return CreateParameterList(names.Select(n => SyntaxFactory.Parameter(SyntaxFactory.Identifier(n))));
    }

    public static CSSyntax.ParameterListSyntax CreateParameterList(IEnumerable<SyntaxNode> ps)
    {
        return SyntaxFactory.ParameterList(SyntaxFactory.SeparatedList(ps.Cast<CSSyntax.ParameterSyntax>()));
    }

    public static ExpressionSyntax NotNothingComparison(ExpressionSyntax otherArgument, bool isReferenceType, bool inExpressionLambda = false)
    {
        var comparand = isReferenceType ? ValidSyntaxFactory.NullExpression : ValidSyntaxFactory.DefaultExpression;
        if (isReferenceType && !inExpressionLambda) {
            return SyntaxFactory.IsPatternExpression(otherArgument, SyntaxFactory.UnaryPattern(SyntaxFactory.ConstantPattern(comparand)));
        }
        return SyntaxFactory.BinaryExpression(CSSyntaxKind.NotEqualsExpression, otherArgument, comparand);
    }

    public static ExpressionSyntax NothingComparison(ExpressionSyntax otherArgument, bool isReferenceType, bool inExpressionLambda = false)
    {
        var comparand = isReferenceType ? ValidSyntaxFactory.NullExpression : ValidSyntaxFactory.DefaultExpression;
        
        if (isReferenceType && !inExpressionLambda) {
            return SyntaxFactory.IsPatternExpression(otherArgument, SyntaxFactory.ConstantPattern(comparand));
        }

        return SyntaxFactory.BinaryExpression(CSSyntaxKind.EqualsExpression, otherArgument, comparand);
    }

    public CSSyntax.NameSyntax GetFullyQualifiedNameSyntax(INamespaceOrTypeSymbol symbol,
        bool allowGlobalPrefix = true)
    {
        switch (symbol) {
            case ITypeSymbol ts:
                var nameSyntax = (CSSyntax.NameSyntax)GetTypeSyntax(ts);
                if (allowGlobalPrefix)
                    return nameSyntax;
                var globalNameNode = nameSyntax.DescendantNodes()
                    .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.GlobalStatementSyntax>().FirstOrDefault();
                if (globalNameNode != null)
                    nameSyntax = nameSyntax.ReplaceNodes(
                        (globalNameNode.Parent as CSSyntax.QualifiedNameSyntax).Yield(),
                        (orig, _) => orig.Right);
                return nameSyntax;
            case INamespaceSymbol ns:
                return SyntaxFactory.ParseName(ns.GetFullMetadataName());
            default:
                throw new NotImplementedException(
                    $"Fully qualified name for {symbol.GetType().FullName} not implemented");
        }
    }

    public async Task<string> GetClassificationLastTokenAsync(VBSyntax.SimpleImportsClauseSyntax clause)
    {
        // Global imports aren't associated with a document and no need to classify aliases
        if (clause.SyntaxTree.FilePath == string.Empty || clause.Alias != null) { return null;}

        var span = clause.GetLastToken().Span;
        var spans = await Classifier.GetClassifiedSpansAsync(Document, span);

        return spans.Last().ClassificationType;
    }

    public RefKind GetCsRefKind(IParameterSymbol vbParameter, Microsoft.CodeAnalysis.VisualBasic.Syntax.ParameterSyntax optionalParameterSyntax = null)
    {
        if (this.GetCsOriginalSymbolOrNull(vbParameter) is IParameterSymbol csParam) {
            return csParam.RefKind;
        }

        var syntaxNodes = vbParameter?.DeclaringSyntaxReferences.Select(r => r.GetSyntax());
        optionalParameterSyntax ??= syntaxNodes?.OfType<VBSyntax.ParameterSyntax>().FirstOrDefault();

        if (optionalParameterSyntax?.AttributeLists.Any(this.HasOutAttribute) == true) {
            return RefKind.Out;
        }

        return vbParameter?.RefKind ?? RefKind.None;
    }

    public bool IsLinqDelegateExpression(VisualBasicSyntaxNode node)
    {
        var convertedType = SemanticModel.GetTypeInfo(node).ConvertedType;
        if (IsLinqDelegateExpression(convertedType)) {
            return true;
        }

        return false;
    }

    private bool IsLinqDelegateExpression(ITypeSymbol convertedType) =>KnownTypes.System_Linq_Expressions_Expression_T?.Equals(convertedType?.OriginalDefinition, SymbolEqualityComparer.Default) == true;

    public static SyntaxToken GetRefToken(RefKind refKind)
    {
        SyntaxToken token;
        switch (refKind) {
            case RefKind.None:
                token = default(SyntaxToken);
                break;
            case RefKind.Ref:
                token = SyntaxFactory.Token(CSSyntaxKind.RefKeyword);
                break;
            case RefKind.Out:
                token = SyntaxFactory.Token(CSSyntaxKind.OutKeyword);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(refKind), refKind, null);
        }

        return token;
    }

    public async Task<CSharpSyntaxNode> WithRemovedRedundantConversionOrNullAsync(VBSyntax.ExpressionSyntax conversionNode, VBSyntax.ExpressionSyntax conversionArg)
    {
        var csharpArg = await conversionArg.AcceptAsync<ExpressionSyntax>(TriviaConvertingExpressionVisitor);
        var typeInfo = SemanticModel.GetTypeInfo(conversionNode);

        // If written by the user (i.e. not generated during expand phase), maintain intended semantics which could throw sometimes e.g. object o = (int) (object) long.MaxValue;
        var writtenByUser = !conversionNode.HasAnnotation(Simplifier.Annotation);
        var forceTargetType = typeInfo.ConvertedType;
        // TypeConversionAnalyzer can't figure out which type is required for operator/method overloads, inferred func returns or inferred variable declarations
        //      (currently overapproximates for numeric and gets it wrong in non-numeric cases).
        // Future: Avoid more redundant conversions by still calling AddExplicitConversion when writtenByUser avoiding the above and forcing typeInfo.Type
        return writtenByUser ? null : this.TypeConversionAnalyzer.AddExplicitConversion(conversionArg, csharpArg,
            forceTargetType: forceTargetType, defaultToCast: true);
    }

    public SemanticModelExtensions.RefConversion GetRefConversionType(VBSyntax.ArgumentSyntax node, VBSyntax.ArgumentListSyntax argList, ImmutableArray<IParameterSymbol> parameters, out string argName, out RefKind refKind)
    {
        var parameter = node.IsNamed && node is VBSyntax.SimpleArgumentSyntax sas
            ? parameters.FirstOrDefault(p => p.Name.Equals(sas.NameColonEquals.Name.Identifier.ValueText, StringComparison.OrdinalIgnoreCase))
            : parameters.ElementAtOrDefault(argList.Arguments.IndexOf(node));
        if (parameter != null) {
            refKind = GetCsRefKind(parameter);
            argName = parameter.Name;
        } else {
            refKind = RefKind.None;
            argName = null;
        }
        return SemanticModel.NeedsVariableForArgument(node, refKind);
    }
}