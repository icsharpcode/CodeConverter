using System;
using System.Collections.Immutable;
using ICSharpCode.CodeConverter.Util.FromRoslyn;
using ICSharpCode.CodeConverter.VB.Trivia;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;
using ArgumentListSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ArgumentListSyntax;
using ArgumentSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ArgumentSyntax;
using ArrayRankSpecifierSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ArrayRankSpecifierSyntax;
using AttributeListSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.AttributeListSyntax;
using AttributeSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.AttributeSyntax;
using BinaryExpressionSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.BinaryExpressionSyntax;
using ExpressionSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ExpressionSyntax;
using IdentifierNameSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.IdentifierNameSyntax;
using InterpolatedStringContentSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.InterpolatedStringContentSyntax;
using InterpolationAlignmentClauseSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.InterpolationAlignmentClauseSyntax;
using InterpolationFormatClauseSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.InterpolationFormatClauseSyntax;
using InvocationExpressionSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.InvocationExpressionSyntax;
using MemberAccessExpressionSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.MemberAccessExpressionSyntax;
using NameSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.NameSyntax;
using OrderingSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.OrderingSyntax;
using ParameterListSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ParameterListSyntax;
using ParameterSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ParameterSyntax;
using QueryClauseSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.QueryClauseSyntax;
using SimpleNameSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.SimpleNameSyntax;
using StatementSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.StatementSyntax;
using SyntaxFactory = Microsoft.CodeAnalysis.VisualBasic.SyntaxFactory;
using SyntaxFacts = Microsoft.CodeAnalysis.VisualBasic.SyntaxFacts;
using SyntaxKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;
using TupleElementSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TupleElementSyntax;
using TypeArgumentListSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TypeArgumentListSyntax;
using TypeOfExpressionSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TypeOfExpressionSyntax;
using TypeParameterConstraintClauseSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TypeParameterConstraintClauseSyntax;
using TypeParameterListSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TypeParameterListSyntax;
using TypeParameterSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TypeParameterSyntax;
using TypeSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TypeSyntax;

namespace ICSharpCode.CodeConverter.VB;

/// <summary>
/// TODO: Split into DeclarationNodeVisitor and ExpressionNodeVisitor to match VB -> C# architecture
/// </summary>
internal class NodesVisitor : CS.CSharpSyntaxVisitor<VisualBasicSyntaxNode>
{
    private readonly CS.CSharpCompilation _compilation;
    private readonly SemanticModel _semanticModel;
    private readonly VisualBasicCompilation _vbViewOfCsSymbols;
    private readonly SyntaxGenerator _vbSyntaxGenerator;
    private readonly List<CSSyntax.UsingDirectiveSyntax> _importsToConvert = new();
    private readonly HashSet<string> _extraImports = new();
    private readonly CSharpHelperMethodDefinition _cSharpHelperMethodDefinition;
    private readonly CommonConversions _commonConversions;
    private readonly NativeIntegerOperators _nativeIntegerOperators;
    private readonly VbMemberNames _vbMemberNames;
    private readonly InheritedParameterDefaults _inheritedParameterDefaults;

    private int _placeholder = 1;
    private readonly bool _outputWillBeOverflowChecked;
    private readonly DelegateParamsArguments _delegateParamsArguments;
    public CommentConvertingVisitorWrapper<VisualBasicSyntaxNode> TriviaConvertingVisitor { get; }
    public LanguageVersion LanguageVersion { get => _vbViewOfCsSymbols.Options.ParseOptions.LanguageVersion; }

    private string GeneratePlaceholder(string v)
    {
        return $"__{v}{_placeholder++}__";
    }

    public NodesVisitor(CS.CSharpCompilation compilation, SemanticModel semanticModel,
        VisualBasicCompilation vbViewOfCsSymbols, SyntaxGenerator vbSyntaxGenerator, bool outputWillBeOverflowChecked)
    {
        _compilation = compilation;
        _semanticModel = semanticModel;
        _vbMemberNames = new VbMemberNames(semanticModel.Compilation);
        _vbViewOfCsSymbols = vbViewOfCsSymbols;
        _vbSyntaxGenerator = vbSyntaxGenerator;
        _outputWillBeOverflowChecked = outputWillBeOverflowChecked;
        TriviaConvertingVisitor = new CommentConvertingVisitorWrapper<VisualBasicSyntaxNode>(this);
        _commonConversions = new CommonConversions(semanticModel, vbSyntaxGenerator, TriviaConvertingVisitor, _outputWillBeOverflowChecked);
        _nativeIntegerOperators = new NativeIntegerOperators(semanticModel, _commonConversions);
        _delegateParamsArguments = new DelegateParamsArguments(semanticModel, GetTypeSyntax);
        _cSharpHelperMethodDefinition = new CSharpHelperMethodDefinition();
        _inheritedParameterDefaults = new InheritedParameterDefaults(_commonConversions, _semanticModel.Compilation);
    }

    public override VisualBasicSyntaxNode DefaultVisit(SyntaxNode node)
    {
        throw new NotImplementedException($"Conversion for {CS.CSharpExtensions.Kind(node)} not implemented, please report this issue")
            .WithNodeInformation(node);
    }

    public override VisualBasicSyntaxNode VisitCompilationUnit(CSSyntax.CompilationUnitSyntax node)
    {
        _importsToConvert.AddRange(node.Usings);
        foreach (var @extern in node.Externs)
            @extern.Accept(TriviaConvertingVisitor);
        var attributes = SyntaxFactory.List(node.AttributeLists.Select(a => SyntaxFactory.AttributesStatement(SyntaxFactory.SingletonList((AttributeListSyntax)a.Accept(TriviaConvertingVisitor)))));
        var members = SyntaxFactory.List(node.Members.Select(m => (StatementSyntax)m.Accept(TriviaConvertingVisitor)));

        //TODO Add Usings from compilationoptions
        var importsStatementSyntaxes = SyntaxFactory.List(TidyImportsList(_importsToConvert).Select(import => (ImportsStatementSyntax) import.Accept(TriviaConvertingVisitor)).Concat(_extraImports.Select(Import)));
        return SyntaxFactory.CompilationUnit(
            SyntaxFactory.List<OptionStatementSyntax>(),
            importsStatementSyntaxes,
            attributes,
            members
        );
    }
    private static IEnumerable<CSSyntax.UsingDirectiveSyntax> TidyImportsList(IEnumerable<CSSyntax.UsingDirectiveSyntax> usings)
    {
        return usings
            .GroupBy(x => x.ToString())
            .Select(g => g.First());
    }

    private static ImportsStatementSyntax Import(string import)
    {
        return SyntaxFactory.ImportsStatement(SyntaxFactory.SingletonSeparatedList<ImportsClauseSyntax>(SyntaxFactory.SimpleImportsClause(SyntaxFactory.ParseName(import))));
    }

    #region Attributes
    public override VisualBasicSyntaxNode VisitAttributeList(CSSyntax.AttributeListSyntax node)
    {
        return SyntaxFactory.AttributeList(SyntaxFactory.SeparatedList(node.Attributes.Select(a => (AttributeSyntax)a.Accept(TriviaConvertingVisitor))));
    }

    public override VisualBasicSyntaxNode VisitAttribute(CSSyntax.AttributeSyntax node)
    {
        var list = (CSSyntax.AttributeListSyntax)node.Parent;
        return SyntaxFactory.Attribute((AttributeTargetSyntax)list.Target?.Accept(TriviaConvertingVisitor), (TypeSyntax)node.Name.Accept(TriviaConvertingVisitor), (ArgumentListSyntax)node.ArgumentList?.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitAttributeTargetSpecifier(CSSyntax.AttributeTargetSpecifierSyntax node)
    {
        SyntaxToken id;
        switch (CS.CSharpExtensions.Kind(node.Identifier)) {
            case CS.SyntaxKind.AssemblyKeyword:
                id = SyntaxFactory.Token(SyntaxKind.AssemblyKeyword);
                break;
            case CS.SyntaxKind.ReturnKeyword:
                // not necessary, return attributes are moved by ConvertAndSplitAttributes.
                return null;
            default:
                throw new NotSupportedException();
        }
        return SyntaxFactory.AttributeTarget(id);
    }

    public override VisualBasicSyntaxNode VisitAttributeArgumentList(CSSyntax.AttributeArgumentListSyntax node)
    {
        return SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(node.Arguments.Select(a => (ArgumentSyntax)a.Accept(TriviaConvertingVisitor))));
    }

    public override VisualBasicSyntaxNode VisitAttributeArgument(CSSyntax.AttributeArgumentSyntax node)
    {
        NameColonEqualsSyntax name = null;
        if (node.NameColon != null) {
            name = SyntaxFactory.NameColonEquals((IdentifierNameSyntax)node.NameColon.Name.Accept(TriviaConvertingVisitor));
        } else if (node.NameEquals != null) {
            name = SyntaxFactory.NameColonEquals((IdentifierNameSyntax)node.NameEquals.Name.Accept(TriviaConvertingVisitor));
        }
        var value = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        return SyntaxFactory.SimpleArgument(name, value);
    }
    #endregion

    public override VisualBasicSyntaxNode VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node) => ConvertNamespaceDeclaration(node);

    public override VisualBasicSyntaxNode VisitNamespaceDeclaration(CSSyntax.NamespaceDeclarationSyntax node) => ConvertNamespaceDeclaration(node);

    private VisualBasicSyntaxNode ConvertNamespaceDeclaration(BaseNamespaceDeclarationSyntax node)
    {
        foreach (var @using in node.Usings)
            _importsToConvert.AddRange(node.Usings);
        foreach (var @extern in node.Externs)
            @extern.Accept(TriviaConvertingVisitor);
        var members = node.Members.Select(m => (StatementSyntax)m.Accept(TriviaConvertingVisitor));

        return SyntaxFactory.NamespaceBlock(
            SyntaxFactory.NamespaceStatement((NameSyntax)node.Name.Accept(TriviaConvertingVisitor)),
            SyntaxFactory.List(members)
        );
    }

    public override VisualBasicSyntaxNode VisitUsingDirective(CSSyntax.UsingDirectiveSyntax node)
    {
        var nameToImport = _semanticModel.GetSymbolInfo(node.Name).Symbol is INamespaceOrTypeSymbol toImport
            ? _commonConversions.GetFullyQualifiedNameSyntax(toImport, false)
            : (NameSyntax)node.Name.Accept(TriviaConvertingVisitor);
        SimpleImportsClauseSyntax clause = SyntaxFactory.SimpleImportsClause(nameToImport);

        if (node.Alias != null) {
            var name = node.Alias.Name;
            var id = _commonConversions.ConvertIdentifier(name.Identifier);
            var alias = SyntaxFactory.ImportAliasClause(id);
            clause = clause.WithAlias(alias);
        }

        return SyntaxFactory.ImportsStatement(SyntaxFactory.SingletonSeparatedList<ImportsClauseSyntax>(clause));
    }

    #region Namespace Members

    public override VisualBasicSyntaxNode VisitClassDeclaration(CSSyntax.ClassDeclarationSyntax node)
    {
        var members = ConvertMembers(node).ToList();
        var id = _commonConversions.ConvertIdentifier(node.Identifier);

        List<InheritsStatementSyntax> inherits = new List<InheritsStatementSyntax>();
        List<ImplementsStatementSyntax> implements = new List<ImplementsStatementSyntax>();
        _commonConversions.ConvertBaseList(node, inherits, implements);
        var declaredSymbol = _semanticModel.GetDeclaredSymbol(node) as INamedTypeSymbol;
        members.AddRange(_cSharpHelperMethodDefinition.GetExtraMembers(declaredSymbol));
        if (CanBeModule(node)) {
            return SyntaxFactory.ModuleBlock(
                SyntaxFactory.ModuleStatement(
                    SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), CommonConversions.ConvertModifiers(node.Modifiers, TokenContext.InterfaceOrModule),
                    id, (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor)
                ),
                SyntaxFactory.List(inherits),
                SyntaxFactory.List(implements),
                SyntaxFactory.List(members)
            );
        }

        return SyntaxFactory.ClassBlock(
            SyntaxFactory.ClassStatement(
                SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), ConvertTypeModifiers(node),
                id, (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor)
            ),
            SyntaxFactory.List(inherits),
            SyntaxFactory.List(implements),
            SyntaxFactory.List(members)
        );
    }

    private IEnumerable<StatementSyntax> ConvertMembers(CSSyntax.TypeDeclarationSyntax node)
    {
        var members = node.Members.Select(m => (StatementSyntax)m.Accept(TriviaConvertingVisitor));
        var newmembers = _commonConversions.InsertGeneratedClassMemberDeclarations(SyntaxFactory.List(members), node, CanBeModule(node));
        return newmembers;
    }

    public override VisualBasicSyntaxNode VisitStructDeclaration(CSSyntax.StructDeclarationSyntax node)
    {
        var members = ConvertMembers(node).ToList();

        List<InheritsStatementSyntax> inherits = new List<InheritsStatementSyntax>();
        List<ImplementsStatementSyntax> implements = new List<ImplementsStatementSyntax>();
        _commonConversions.ConvertBaseList(node, inherits, implements);
        var declaredSymbol = _semanticModel.GetDeclaredSymbol(node) as INamedTypeSymbol;
        members.AddRange(_cSharpHelperMethodDefinition.GetExtraMembers(declaredSymbol));

        return SyntaxFactory.StructureBlock(
            SyntaxFactory.StructureStatement(
                SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), ConvertTypeModifiers(node), _commonConversions.ConvertIdentifier(node.Identifier),
                (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor)
            ),
            SyntaxFactory.List(inherits),
            SyntaxFactory.List(implements),
            SyntaxFactory.List(members)
        );
    }

    public override VisualBasicSyntaxNode VisitInterfaceDeclaration(CSSyntax.InterfaceDeclarationSyntax node)
    {
        var members = ConvertMembers(node).ToArray();

        List<InheritsStatementSyntax> inherits = new List<InheritsStatementSyntax>();
        List<ImplementsStatementSyntax> implements = new List<ImplementsStatementSyntax>();
        _commonConversions.ConvertBaseList(node, inherits, implements);

        return SyntaxFactory.InterfaceBlock(
            SyntaxFactory.InterfaceStatement(
                SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), ConvertTypeModifiers(node), _commonConversions.ConvertIdentifier(node.Identifier),
                (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor)
            ),
            SyntaxFactory.List(inherits),
            SyntaxFactory.List(implements),
            SyntaxFactory.List(members)
        );
    }

    public override VisualBasicSyntaxNode VisitEnumDeclaration(CSSyntax.EnumDeclarationSyntax node)
    {
        var members = node.Members.Select(m => (StatementSyntax)m.Accept(TriviaConvertingVisitor));
        var baseType = (TypeSyntax)node.BaseList?
            .Types.OfType<CSSyntax.SimpleBaseTypeSyntax>().Single().Type.Accept(TriviaConvertingVisitor);
        return SyntaxFactory.EnumBlock(
            SyntaxFactory.EnumStatement(
                SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), ConvertTypeModifiers(node), _commonConversions.ConvertIdentifier(node.Identifier),
                baseType == null ? null : SyntaxFactory.SimpleAsClause(baseType)
            ),
            SyntaxFactory.List(members)
        );
    }

    public override VisualBasicSyntaxNode VisitEnumMemberDeclaration(CSSyntax.EnumMemberDeclarationSyntax node)
    {
        var initializer = (ExpressionSyntax)node.EqualsValue?.Value.Accept(TriviaConvertingVisitor);
        return SyntaxFactory.EnumMemberDeclaration(
            SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), _commonConversions.ConvertIdentifier(node.Identifier),
            initializer == null ? null : SyntaxFactory.EqualsValue(initializer)
        );
    }

    public override VisualBasicSyntaxNode VisitDelegateDeclaration(CSSyntax.DelegateDeclarationSyntax node)
    {
        var id = _commonConversions.ConvertIdentifier(node.Identifier);
        var methodInfo = _semanticModel.GetDeclaredSymbol(node) as INamedTypeSymbol;
        if (methodInfo?.DelegateInvokeMethod.GetReturnType()?.SpecialType == SpecialType.System_Void) {
            return SyntaxFactory.DelegateSubStatement(
                SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), ConvertTypeModifiers(node),
                id, (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor),
                (ParameterListSyntax)node.ParameterList?.Accept(TriviaConvertingVisitor),
                null
            );
        }

        return SyntaxFactory.DelegateFunctionStatement(
            SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), ConvertTypeModifiers(node),
            id, (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor),
            (ParameterListSyntax)node.ParameterList?.Accept(TriviaConvertingVisitor),
            SyntaxFactory.SimpleAsClause((TypeSyntax)node.ReturnType.Accept(TriviaConvertingVisitor))
        );
    }

    #endregion

    #region Type Members

    public override VisualBasicSyntaxNode VisitFieldDeclaration(CSSyntax.FieldDeclarationSyntax node)
    {
        var modifiers = CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node));
        if (modifiers.Count == 0)
            modifiers = modifiers.Add(SyntaxFactory.Token(SyntaxKind.PrivateKeyword));

        return SyntaxFactory.FieldDeclaration(
            SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))),
            modifiers, _commonConversions.RemodelVariableDeclaration(node.Declaration)
        );
    }

    public override VisualBasicSyntaxNode VisitConstructorDeclaration(CSSyntax.ConstructorDeclarationSyntax node)
    {
        var initializer = new[] { (StatementSyntax)node.Initializer?.Accept(TriviaConvertingVisitor) }.Where(x => x != null);
        return SyntaxFactory.ConstructorBlock(
            SyntaxFactory.SubNewStatement(
                SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))), CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node), true),
                (ParameterListSyntax)node.ParameterList?.Accept(TriviaConvertingVisitor)
            ),
            SyntaxFactory.List(initializer.Concat(_commonConversions.ConvertBody(node.Body, node.ExpressionBody, false)))
        );
    }

    public override VisualBasicSyntaxNode VisitIsPatternExpression(CSSyntax.IsPatternExpressionSyntax node)
    {
        ExpressionSyntax lhs = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        var converted = ConvertPattern(node, lhs, _semanticModel.GetTypeInfo(node.Expression).Type, node.Pattern);
        // In C# "is" binds tighter than ==, but VB's comparison operators (including Is) share one precedence level
        return node.Parent is CSSyntax.BinaryExpressionSyntax ? SyntaxFactory.ParenthesizedExpression(converted) : converted;
    }

    /// <remarks>
    /// Separate from the visitor so that a negated pattern can convert the pattern it wraps.
    /// The type of the value under test travels along because picking the right comparison depends on it.
    /// </remarks>
    private ExpressionSyntax ConvertPattern(CSSyntax.IsPatternExpressionSyntax node, ExpressionSyntax lhs, ITypeSymbol lhsType, CSSyntax.PatternSyntax pattern)
    {
        switch (pattern) {
            case CSSyntax.DeclarationPatternSyntax d: {
                var left = (ExpressionSyntax)d.Designation.Accept(TriviaConvertingVisitor);
                ExpressionSyntax right = SyntaxFactory.TryCastExpression(
                    lhs,
                    (TypeSyntax)d.Type.Accept(TriviaConvertingVisitor));

                var tryCast = CreateInlineAssignmentExpression(left, right, GetStructOrClassSymbol(node));
                var nothingExpression = SyntaxFactory.LiteralExpression(SyntaxKind.NothingLiteralExpression,
                    SyntaxFactory.Token(SyntaxKind.NothingKeyword));
                return SyntaxFactory.IsNotExpression(tryCast, nothingExpression);
            }
            case CSSyntax.TypePatternSyntax tp:
                return SyntaxFactory.TypeOfIsExpression(lhs, (TypeSyntax)tp.Type.Accept(TriviaConvertingVisitor));
            case CSSyntax.UnaryPatternSyntax u when u.OperatorToken.IsKind(CS.SyntaxKind.NotKeyword):
                return NegatePattern(ConvertPattern(node, lhs, lhsType, u.Pattern));
            case CSSyntax.RelationalPatternSyntax rel:
                return ConvertRelationalPattern(lhs, lhsType, rel);
            case CSSyntax.ConstantPatternSyntax cps: {
                // an identifier bound to a type is a type test, not a comparison against a value
                if (_semanticModel.GetSymbolInfo(cps.Expression).ExtractBestMatch<ITypeSymbol>() is { } typeSymbol) {
                    return SyntaxFactory.TypeOfIsExpression(lhs,
                        (TypeSyntax)_commonConversions.VbSyntaxGenerator.TypeExpression(typeSymbol));
                }

                var constant = (ExpressionSyntax)cps.Expression.Accept(TriviaConvertingVisitor);

                if (cps.Expression.IsKind(CS.SyntaxKind.NullLiteralExpression)) {
                    return SyntaxFactory.IsExpression(lhs, constant);
                }

                // On a nullable value type, = lifts to Boolean? (which throws when narrowed from Nothing), and
                // Equals compares the boxed types, so a Long? holding 5 is never Equals to the Integer 5
                if (lhsType.IsNullable()) {
                    throw new NotSupportedException("A constant pattern on a nullable value type is not converted.");
                }

                // NaN matches NaN in a pattern, but = never does
                if (lhsType != null && lhsType.IsValueType && _semanticModel.GetConstantValue(cps.Expression).Value is double.NaN or float.NaN) {
                    var isNaN = SyntaxFactory.SimpleMemberAccessExpression(
                        (ExpressionSyntax)_commonConversions.VbSyntaxGenerator.TypeExpression(lhsType),
                        SyntaxFactory.Token(SyntaxKind.DotToken), SyntaxFactory.IdentifierName(nameof(double.IsNaN)));
                    return SyntaxFactory.InvocationExpression(isNaN, ExpressionSyntaxExtensions.CreateArgList(lhs));
                }

                // A constant pattern compares by value. VB's = does that on a value type, but on an
                // Object it goes through late binding and throws where C# would answer False, so
                // anything not known to be a value type is compared through Equals instead.
                if (lhsType != null && lhsType.IsValueType) {
                    return SyntaxFactory.EqualsExpression(lhs, constant);
                }

                return SyntaxFactory.InvocationExpression(SyntaxFactory.IdentifierName(nameof(Equals)),
                    ExpressionSyntaxExtensions.CreateArgList(lhs, constant));
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(node), pattern, null);
        }
    }

    /// <remarks>
    /// "x is &gt; 0" and its siblings are plain comparisons once the value under test is known.
    /// On anything but a non-nullable value type, the pattern also tests the type or that a value is
    /// present, which a plain comparison would silently drop (late binding, or a lifted Boolean?).
    /// </remarks>
    private ExpressionSyntax ConvertRelationalPattern(ExpressionSyntax lhs, ITypeSymbol lhsType, CSSyntax.RelationalPatternSyntax pattern)
    {
        if (lhsType == null || !lhsType.IsValueType || lhsType.IsNullable()) {
            throw new NotSupportedException("A relational pattern is only converted when the value under test is a non-nullable value type.");
        }

        var value = (ExpressionSyntax)pattern.Expression.Accept(TriviaConvertingVisitor);
        var op = pattern.OperatorToken;

        if (op.IsKind(CS.SyntaxKind.GreaterThanToken)) {
            return SyntaxFactory.GreaterThanExpression(lhs, value);
        }
        if (op.IsKind(CS.SyntaxKind.GreaterThanEqualsToken)) {
            return SyntaxFactory.GreaterThanOrEqualExpression(lhs, value);
        }
        if (op.IsKind(CS.SyntaxKind.LessThanToken)) {
            return SyntaxFactory.LessThanExpression(lhs, value);
        }
        if (op.IsKind(CS.SyntaxKind.LessThanEqualsToken)) {
            return SyntaxFactory.LessThanOrEqualExpression(lhs, value);
        }

        throw new ArgumentOutOfRangeException(nameof(pattern), op.Text, null);
    }

    /// <remarks>
    /// Visual Basic can negate a type test and a Nothing test in place, which reads far better
    /// than wrapping the whole condition in Not.
    /// </remarks>
    private static ExpressionSyntax NegatePattern(ExpressionSyntax converted)
    {
        switch (converted) {
            case TypeOfExpressionSyntax typeOf when typeOf.IsKind(SyntaxKind.TypeOfIsExpression):
                return SyntaxFactory.TypeOfIsNotExpression(typeOf.Expression, typeOf.Type);
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsNotExpression):
                return SyntaxFactory.IsExpression(binary.Left, binary.Right);
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsExpression):
                return SyntaxFactory.IsNotExpression(binary.Left, binary.Right);
            default:
                return SyntaxFactory.NotExpression(SyntaxFactory.ParenthesizedExpression(converted));
        }
    }

    public override VisualBasicSyntaxNode VisitDeclarationExpression(CSSyntax.DeclarationExpressionSyntax node)
    {
        return node.Designation.Accept(TriviaConvertingVisitor);
    }

    public override VisualBasicSyntaxNode VisitSingleVariableDesignation(CSSyntax.SingleVariableDesignationSyntax node)
    {
        return SyntaxFactory.IdentifierName(_commonConversions.ConvertIdentifier(node.Identifier));
    }

    public override VisualBasicSyntaxNode VisitDiscardDesignation(CSSyntax.DiscardDesignationSyntax node)
    {
        return SyntaxFactory.IdentifierName("__");
    }

    public override VisualBasicSyntaxNode VisitConstructorInitializer(CSSyntax.ConstructorInitializerSyntax node)
    {
        var initializerExpression = GetInitializerExpression(node);
        var newMethodCall = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
            initializerExpression, SyntaxFactory.Token(SyntaxKind.DotToken),
            SyntaxFactory.IdentifierName("New"));

        return SyntaxFactory.ExpressionStatement(SyntaxFactory.InvocationExpression(newMethodCall, (ArgumentListSyntax)node.ArgumentList.Accept(TriviaConvertingVisitor)));
    }

    private static ExpressionSyntax GetInitializerExpression(CSSyntax.ConstructorInitializerSyntax node)
    {
        if (node.IsKind(CS.SyntaxKind.BaseConstructorInitializer)) {
            return SyntaxFactory.MyBaseExpression();
        }

        if (node.IsKind(CS.SyntaxKind.ThisConstructorInitializer)) {
            return SyntaxFactory.MeExpression();
        }

        throw new ArgumentOutOfRangeException(nameof(node), node, $"{CS.CSharpExtensions.Kind(node)} unknown");
    }

    public override VisualBasicSyntaxNode VisitDestructorDeclaration(CSSyntax.DestructorDeclarationSyntax node)
    {
        return SyntaxFactory.SubBlock(
            SyntaxFactory.SubStatement(
                SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor))),
                SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.ProtectedKeyword), SyntaxFactory.Token(SyntaxKind.OverridesKeyword)),
                SyntaxFactory.Identifier("Finalize"), null,
                (ParameterListSyntax)node.ParameterList?.Accept(TriviaConvertingVisitor),
                null, null, null
            ), _commonConversions.ConvertBody(node.Body, node.ExpressionBody, false)
        );
    }

    public override VisualBasicSyntaxNode VisitMethodDeclaration(CSSyntax.MethodDeclarationSyntax node)
    {
        var isIteratorState = new MethodBodyExecutableStatementVisitor(_semanticModel, TriviaConvertingVisitor, _commonConversions);
        bool requiresBody = node.Body != null || node.ExpressionBody != null || node.Modifiers.Any(m => m.IsKind(CS.SyntaxKind.ExternKeyword, CS.SyntaxKind.PartialKeyword));
        var methodInfo = _semanticModel.GetDeclaredSymbol(node);
        bool isVoidSub = methodInfo?.GetReturnType()?.SpecialType == SpecialType.System_Void;
        var block = _commonConversions.ConvertBody(node.Body, node.ExpressionBody, !isVoidSub, isIteratorState);
        var id = _commonConversions.ConvertIdentifier(node.Identifier);
        var attributes = SyntaxFactory.List(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor)));
        var parameterList = (ParameterListSyntax)node.ParameterList?.Accept(TriviaConvertingVisitor);
        var modifiers = CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node));
        if (isIteratorState.IsIterator)
            modifiers = modifiers.Add(SyntaxFactory.Token(SyntaxKind.IteratorKeyword));
        if (methodInfo is IMethodSymbol method && IsPrivateEntryPointCandidate(method))
            modifiers = WithFriendInsteadOfPrivate(modifiers);
        if (node.ParameterList.Parameters.Count > 0 && node.ParameterList.Parameters[0].Modifiers.Any(CS.SyntaxKind.ThisKeyword)) {
            attributes = attributes.Insert(0, SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Attribute(null, SyntaxFactory.ParseTypeName("Extension"), SyntaxFactory.ArgumentList()))));
            if (!((CS.CSharpSyntaxTree)node.SyntaxTree).HasUsingDirective("System.Runtime.CompilerServices"))
                _extraImports.Add(nameof(System) + "." + nameof(System.Runtime) + "." + nameof(System.Runtime.CompilerServices));
        }
        modifiers = WithOverloadsIfNeeded(modifiers, node, methodInfo);
        var implementsClause = methodInfo == null ? null : CreateImplementsClauseSyntaxOrNull(methodInfo, ref id);
        if (isVoidSub) {
            var stmt = SyntaxFactory.SubStatement(
                attributes,
                modifiers,
                id, (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor),
                parameterList,
                null, null, implementsClause
            );
            if (!requiresBody) return stmt;
            return SyntaxFactory.SubBlock(stmt, block);
        } else {
            var stmt = SyntaxFactory.FunctionStatement(
                attributes,
                modifiers,
                id, (TypeParameterListSyntax)node.TypeParameterList?.Accept(TriviaConvertingVisitor),
                parameterList,
                SyntaxFactory.SimpleAsClause((TypeSyntax)node.ReturnType.Accept(TriviaConvertingVisitor)), null, implementsClause
            );
            if (!requiresBody) return stmt;
            return SyntaxFactory.FunctionBlock(stmt, block);
        }
    }

    /// <summary>
    /// A VB method or property declared without Overloads, Overrides or Shadows hides every accessible inherited member
    /// of the same name (case-insensitively, BC40003), also in interfaces, whereas C# only hides the same signature.
    /// Overloads keeps the C# lookup. Once one member of a name is Overloads or Overrides, VB requires Overloads on the
    /// others in the type (BC31409). A Module inherits nothing and doesn't allow Overloads (BC36917).
    /// Only an inherited member of the same kind counts: VB can't overload a property with a method (or the reverse),
    /// so such a member stays hidden by name either way.
    /// https://learn.microsoft.com/en-us/dotnet/visual-basic/language-reference/modifiers/overloads
    /// </summary>
    private SyntaxTokenList WithOverloadsIfNeeded(SyntaxTokenList modifiers, CSSyntax.MemberDeclarationSyntax node, ISymbol member)
    {
        if (member == null || modifiers.Any(SyntaxKind.OverloadsKeyword) || GetMemberContext(node) == TokenContext.MemberInModule) return modifiers;
        var hasOverrideOfSameName = member.ContainingType.GetMembers(member.Name).Except(member.Yield()).Any(m => m.IsOverride);
        var needsOverloads = hasOverrideOfSameName || !member.IsOverride && IsOverloadable(member) && HasAccessibleInheritedNamesake(member);
        return needsOverloads ? modifiers.Add(SyntaxFactory.Token(SyntaxKind.OverloadsKeyword)) : modifiers;
    }

    private static bool IsOverloadable(ISymbol member) =>
        member is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IPropertySymbol { ExplicitInterfaceImplementations.IsEmpty: true };

    /// <remarks>Compares the names VB declares: an indexer is "this[]" in C#.</remarks>
    private bool HasAccessibleInheritedNamesake(ISymbol member) =>
        _vbMemberNames.InheritedMembersByName(member.ContainingType)[_vbMemberNames.Of(member)].Any(m => m.Kind == member.Kind && IsOverloadable(m));

    /// <remarks>
    /// PERF: for a member that isn't an explicit implementation, every member of every base type and interface is scanned
    /// </remarks>
    private ImplementsClauseSyntax CreateImplementsClauseSyntaxOrNull(ISymbol memberInfo, ref SyntaxToken id)
    {
        var originalId = id;
        var explicitImplementors = memberInfo.ExplicitInterfaceImplementations();
        if (explicitImplementors.Any()) {
            //https://github.com/icsharpcode/CodeConverter/issues/492
            id = WithName(id, _vbMemberNames.ExplicitImplementationNameOf(memberInfo));
        } else {
            var containingType = memberInfo.ContainingType;
            var baseClassesAndInterfaces = containingType.GetAllBaseClassesAndInterfaces(true);
            explicitImplementors = baseClassesAndInterfaces.Except(new[] { containingType })
                .SelectMany(t => t.GetMembers().Where(m => memberInfo.Name.EndsWith(m.Name, StringComparison.InvariantCulture)))
                .Where(m => containingType.FindImplementationForInterfaceMember(m)?.Equals(memberInfo, SymbolEqualityComparer.IncludeNullability) == true)
                .ToImmutableArray();
        }

        return !explicitImplementors.Any() ? null : CreateImplementsClauseSyntax(explicitImplementors, originalId);
    }

    /// <summary>
    /// C# takes a private static Main as the entry point, VB reports BC30737 (No accessible 'Main') for a Private one.
    /// Friend is accessible to the compiler without adding the method to the public API.
    /// </summary>
    /// <remarks>
    /// The C# entry point signatures VB can also run: https://learn.microsoft.com/dotnet/csharp/fundamentals/program-structure/main-command-line
    /// A partial method must stay Private in VB (BC31431), and an interface method can't be Friend (BC30270).
    /// </remarks>
    private static bool IsPrivateEntryPointCandidate(IMethodSymbol method) =>
        method.DeclaredAccessibility == Accessibility.Private && IsEntryPointCandidate(method);

    /// <summary>A Private type hides its Main from the VB compiler too, whatever the access of Main.</summary>
    private static bool ContainsEntryPointCandidate(INamedTypeSymbol type) =>
        type.GetMembers("Main").OfType<IMethodSymbol>().Any(IsEntryPointCandidate) || type.GetTypeMembers().Any(ContainsEntryPointCandidate);

    private static bool IsEntryPointCandidate(IMethodSymbol method)
    {
        return method is { IsStatic: true, Name: "Main", IsGenericMethod: false, IsPartialDefinition: false, PartialDefinitionPart: null }
               && method.ContainingType is { IsGenericType: false, TypeKind: not TypeKind.Interface }
               && (method.ReturnsVoid || method.ReturnType.SpecialType == SpecialType.System_Int32)
               && (method.Parameters.Length == 0 || method.Parameters.Length == 1 && method.Parameters[0] is { RefKind: RefKind.None, Type: IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_String } });
    }

    private static SyntaxTokenList WithFriendInsteadOfPrivate(SyntaxTokenList modifiers)
    {
        int privateIndex = modifiers.IndexOf(SyntaxKind.PrivateKeyword);
        if (privateIndex < 0) return modifiers;
        return modifiers.Replace(modifiers[privateIndex], SyntaxFactory.Token(SyntaxKind.FriendKeyword).WithTriviaFrom(modifiers[privateIndex]));
    }

    private ImplementsClauseSyntax CreateImplementsClauseSyntax(IEnumerable<ISymbol> implementors, SyntaxToken id) {
        return SyntaxFactory.ImplementsClause(implementors.Select(x => {
                NameSyntax nameSyntax = _commonConversions.GetFullyQualifiedNameSyntax(x.ContainingSymbol as INamedTypeSymbol);
                return SyntaxFactory.QualifiedName(nameSyntax, SyntaxFactory.IdentifierName(ImplementedMemberName(x, id)));
            }).ToArray()
        );
    }

    public override VisualBasicSyntaxNode VisitPropertyDeclaration(CSSyntax.PropertyDeclarationSyntax node)
    {
        var id = _commonConversions.ConvertIdentifier(node.Identifier);
        var modifiers = WithOverloadsIfNeeded(CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node)), node, _semanticModel.GetDeclaredSymbol(node));
        var initializer = node.Initializer == null ? null
            : SyntaxFactory.EqualsValue((ExpressionSyntax)_commonConversions.ConvertTopLevelExpression(node.Initializer.Value));
        return ConvertPropertyBlock(node, id, modifiers, null, node.ExpressionBody, initializer);
    }

    public override VisualBasicSyntaxNode VisitIndexerDeclaration(CSSyntax.IndexerDeclarationSyntax node)
    {
        var indexer = _semanticModel.GetDeclaredSymbol(node) as IPropertySymbol;
        var id = WithIndexerName(_commonConversions.ConvertIdentifier(node.ThisKeyword), indexer);
        var modifiers = WithOverloadsIfNeeded(CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node)), node, indexer);
        if (indexer != null && _vbMemberNames.NeedsShadows(indexer)) modifiers = WithShadowsInsteadOfOverloads(modifiers);
        if (indexer != null ? VbMemberNames.IsDefaultProperty(indexer) : !modifiers.Any(x => x.IsKind(SyntaxKind.PrivateKeyword))) {
            modifiers = modifiers.Insert(0, SyntaxFactory.Token(SyntaxKind.DefaultKeyword));
        }
        var parameterListSyntax = (ParameterListSyntax) node.ParameterList?.Accept(TriviaConvertingVisitor);
        return ConvertPropertyBlock(node, id, modifiers, parameterListSyntax, node.ExpressionBody, null);
    }

    /// <remarks>
    /// When the default property needs Shadows, no inherited member has its name, so an Overloads from a C# <c>new</c> overloads nothing,
    /// and VB doesn't allow both (BC31408).
    /// </remarks>
    private static SyntaxTokenList WithShadowsInsteadOfOverloads(SyntaxTokenList modifiers) =>
        SyntaxFactory.TokenList(modifiers.Where(m => !m.IsKind(SyntaxKind.OverloadsKeyword))).Add(SyntaxFactory.Token(SyntaxKind.ShadowsKeyword));

    private SyntaxToken WithIndexerName(SyntaxToken id, IPropertySymbol indexer) =>
        indexer == null ? id : WithName(id, _vbMemberNames.Of(indexer));

    private static SyntaxToken WithName(SyntaxToken id, string name) =>
        name == id.ValueText ? id
            : id.CopyAnnotationsTo(CommonConversions.IdentifierEscapedIfKeyword(name).WithLeadingTrivia(id.LeadingTrivia).WithTrailingTrivia(id.TrailingTrivia));

    /// <remarks>
    /// The implementing indexer's own name can differ from the interface indexer's.
    /// </remarks>
    private SyntaxToken ImplementedMemberName(ISymbol interfaceMember, SyntaxToken implementingMemberId) =>
        VbMemberNames.IsNonExplicitIndexer(interfaceMember) ? CommonConversions.IdentifierEscapedIfKeyword(_vbMemberNames.Of(interfaceMember)) : implementingMemberId;

    private VisualBasicSyntaxNode ConvertPropertyBlock(CSSyntax.BasePropertyDeclarationSyntax node,
        SyntaxToken id, SyntaxTokenList modifiers,
        ParameterListSyntax parameterListSyntax, CSSyntax.ArrowExpressionClauseSyntax arrowExpressionClauseSyntax,
        EqualsValueSyntax initializerOrNull)
    {
        ConvertAndSplitAttributes(node.AttributeLists, out SyntaxList<AttributeListSyntax> attributes, out SyntaxList<AttributeListSyntax> returnAttributes);

        bool isIterator = false;
        List<AccessorBlockSyntax> accessors = new List<AccessorBlockSyntax>();
        var hasAccessors = node.AccessorList != null;
        IPropertySymbol declaredSymbol = _semanticModel.GetDeclaredSymbol(node) as IPropertySymbol;
        modifiers = modifiers.AddRange(GetAccessLimitationSyntaxKinds(declaredSymbol).Select(x => SyntaxFactory.Token(x)));
        Func<PropertyStatementSyntax> getStatementSyntax = () => {
            var implementsClauseSyntaxOrNull = declaredSymbol == null ? null : CreateImplementsClauseSyntaxOrNull(declaredSymbol, ref id);
            return SyntaxFactory.PropertyStatement(
                attributes,
                modifiers,
                id,
                parameterListSyntax,
                SyntaxFactory.SimpleAsClause(returnAttributes, (TypeSyntax)node.Type.Accept(TriviaConvertingVisitor)),
                initializerOrNull,
                implementsClauseSyntaxOrNull
            );
        };

        if (hasAccessors && !RequiresAccessorBody(node.AccessorList))
            return getStatementSyntax();

        if (hasAccessors) {
            var csAccessors = node.AccessorList.Accessors;
            bool isAutoImplementedProperty = !node.IsKind(CS.SyntaxKind.IndexerDeclaration) && csAccessors.All(x => x.Body == null);
            foreach (var a in csAccessors)
            {
                accessors.Add(_commonConversions.ConvertAccessor(a, out var isAIterator, isAutoImplementedProperty));
                isIterator |= isAIterator;
            }
            if (isIterator) modifiers = modifiers.Add(SyntaxFactory.Token(SyntaxKind.IteratorKeyword));
        }
        else {
            var accessorStatementSyntax = SyntaxFactory.AccessorStatement(SyntaxKind.GetAccessorStatement,
                SyntaxFactory.Token(SyntaxKind.GetKeyword));
            accessors.Add(SyntaxFactory.GetAccessorBlock(accessorStatementSyntax,
                _commonConversions.ConvertBody(null, arrowExpressionClauseSyntax, true), SyntaxFactory.EndGetStatement()));
        }
        if (!modifiers.Any(m => m.IsKind(SyntaxKind.ReadOnlyKeyword, SyntaxKind.WriteOnlyKeyword))
            && OverriddenPropertyAccessors.CreateMissingAccessorOrNull(declaredSymbol, _semanticModel.Compilation, id, parameterListSyntax,
                () => (TypeSyntax)node.Type.Accept(TriviaConvertingVisitor, false)) is { } missingAccessor) {
            accessors.Insert(missingAccessor.IsKind(SyntaxKind.GetAccessorBlock) ? 0 : accessors.Count, missingAccessor);
        }
        return SyntaxFactory.PropertyBlock(getStatementSyntax(), SyntaxFactory.List(accessors));
    }

    private IEnumerable<SyntaxKind> GetAccessLimitationSyntaxKinds(IPropertySymbol propertySymbol)
    {
        if (propertySymbol.IsReadOnly)
            return SyntaxKind.ReadOnlyKeyword.Yield();
        if (propertySymbol.IsWriteOnly)
            return SyntaxKind.WriteOnlyKeyword.Yield();
        if (OverriddenPropertyAccessors.GetAccessLimitationOrNull(propertySymbol, _semanticModel.Compilation) is { } accessLimitation)
            return accessLimitation.Yield();
        return Enumerable.Empty<SyntaxKind>();
    }

    private static bool RequiresAccessorBody(CSSyntax.AccessorListSyntax accessorListSyntaxOrNull)
    {
        return accessorListSyntaxOrNull.Accessors.Any(a => a.Body != null || a.ExpressionBody != null || a.Modifiers.ContainsDeclaredVisibility());
    }

    private static TokenContext GetMemberContext(CSSyntax.MemberDeclarationSyntax member)
    {
        var parentType = member.GetAncestorOrThis<CSSyntax.TypeDeclarationSyntax>();
        var parentTypeKind = parentType?.Kind();
        switch (parentTypeKind) {
            case CS.SyntaxKind.ClassDeclaration:
                return CanBeModule(parentType) ? TokenContext.MemberInModule : TokenContext.MemberInClass;
            case CS.SyntaxKind.InterfaceDeclaration:
                return TokenContext.MemberInInterface;
            case CS.SyntaxKind.StructDeclaration:
                return TokenContext.MemberInStruct;
            default:
                throw new ArgumentOutOfRangeException(nameof(member), parentTypeKind, null);
        }
    }

    /// <remarks>
    /// A type declared in another type is a member of it: without a modifier it is private, or public in an interface, as in C#.
    /// Friend would expand the access of a protected or private base type (BC30509), and VB doesn't allow it in an interface (BC31070).
    /// A partial type takes its access from any of its parts, and VB makes a nested one without any Public, so a private one says so.
    /// https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/accessibility-levels
    /// </remarks>
    private SyntaxTokenList ConvertTypeModifiers(CSSyntax.MemberDeclarationSyntax type)
    {
        var symbol = _semanticModel.GetDeclaredSymbol(type);
        var context = symbol?.ContainingType switch {
            null => TokenContext.Global,
            { TypeKind: TypeKind.Interface } => TokenContext.TypeInInterface,
            _ => TokenContext.TypeInType
        };
        var modifiers = CommonConversions.ConvertModifiers(type.Modifiers, context);
        var isPrivateWithoutModifier = context == TokenContext.TypeInType && symbol.DeclaredAccessibility == Accessibility.Private
            && !modifiers.Any(m => m.IsKind(SyntaxKind.PrivateKeyword));
        if (isPrivateWithoutModifier) modifiers = modifiers.Insert(0, SyntaxFactory.Token(SyntaxKind.PrivateKeyword));
        return symbol is INamedTypeSymbol namedType && ContainsEntryPointCandidate(namedType) ? WithFriendInsteadOfPrivate(modifiers) : modifiers;
    }

    private static bool CanBeModule(CSSyntax.TypeDeclarationSyntax type) {
        var parentType = type.GetAncestor<CSSyntax.TypeDeclarationSyntax>();
        return type.Modifiers.Any(CS.SyntaxKind.StaticKeyword) && type.TypeParameterList == null && parentType == null;
    }
    public override VisualBasicSyntaxNode VisitEventDeclaration(CSSyntax.EventDeclarationSyntax node)
    {
        ConvertAndSplitAttributes(node.AttributeLists, out SyntaxList<AttributeListSyntax> attributes, out SyntaxList<AttributeListSyntax> returnAttributes);
        var declaredSymbol = _semanticModel.GetDeclaredSymbol(node);
        var id = _commonConversions.ConvertIdentifier(node.Identifier);
        var modifiers = CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node))
            .Add(SyntaxFactory.Token(SyntaxKind.CustomKeyword));
        var implementsClauseSyntaxOrNull = declaredSymbol == null ? null : CreateImplementsClauseSyntaxOrNull(declaredSymbol, ref id);
        var stmt = SyntaxFactory.EventStatement(
            attributes, modifiers, id, null,
            SyntaxFactory.SimpleAsClause(returnAttributes, (TypeSyntax)node.Type.Accept(TriviaConvertingVisitor)),
            implementsClauseSyntaxOrNull
        );
        if (!RequiresAccessorBody(node.AccessorList))
            return stmt;
        var accessors = node.AccessorList?.Accessors.Select(a => _commonConversions.ConvertAccessor(a, out bool unused)).ToList();

        var eventHandlerSymbol = _semanticModel.GetTypeInfo(node.Type).Type.GetDelegateInvokeMethod();
        var raiseEventParameters = eventHandlerSymbol.Parameters.Select(x =>
            SyntaxFactory.Parameter(SyntaxFactory.ModifiedIdentifier(x.Name))
                .WithAsClause(SyntaxFactory.SimpleAsClause(GetTypeSyntax(x.Type)))
        );
        var csEventFieldIdentifier = node.AccessorList?.Accessors
            .SelectMany(AccessorExpressions)
            .OfType<CSSyntax.AssignmentExpressionSyntax>()
            .Select(x => MemberOfThisTypeOrNull(x.Left, declaredSymbol?.ContainingType))
            .FirstOrDefault(x => x != null && IsRaisableFrom(_semanticModel.GetSymbolInfo(x).Symbol, declaredSymbol));
        var eventFieldIdentifier = (IdentifierNameSyntax)csEventFieldIdentifier?.Accept(TriviaConvertingVisitor, false);

        var raiseEventAccessor = SyntaxFactory.RaiseEventAccessorBlock(
            SyntaxFactory.RaiseEventAccessorStatement(
                attributes,
                SyntaxFactory.TokenList(),
                SyntaxFactory.ParameterList(SyntaxFactory.SeparatedList(raiseEventParameters))
            )
        );
        if (eventFieldIdentifier != null) {
            if (_semanticModel.GetSymbolInfo(csEventFieldIdentifier).Symbol.Kind == SymbolKind.Event) {
                raiseEventAccessor = raiseEventAccessor.WithStatements(SyntaxFactory.SingletonList(
                        (StatementSyntax)SyntaxFactory.RaiseEventStatement(eventFieldIdentifier,
                            SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(raiseEventParameters.Select(x => SyntaxFactory.SimpleArgument(SyntaxFactory.IdentifierName(x.Identifier.Identifier))).Cast<ArgumentSyntax>())))
                    )
                );
            } else {
                if ((int)LanguageVersion < 14) {
                    var conditionalStatement = (StatementSyntax) _vbSyntaxGenerator.IfStatement(
                        _vbSyntaxGenerator.ReferenceNotEqualsExpression(eventFieldIdentifier,
                            _vbSyntaxGenerator.NullLiteralExpression()),
                        SyntaxFactory.InvocationExpression(
                            SyntaxFactory.ParseExpression(eventFieldIdentifier.Identifier.ValueText),
                            raiseEventParameters.Select(x => SyntaxFactory.IdentifierName(x.Identifier.Identifier)).CreateVbArgList()).Yield()
                    );
                    raiseEventAccessor = raiseEventAccessor.WithStatements(SyntaxFactory.SingletonList(conditionalStatement));
                } else {
                    var invocationExpression =
                        SyntaxFactory.InvocationExpression(
                            SyntaxFactory.ParseExpression(
                                eventFieldIdentifier.Identifier.ValueText +
                                "?"), //I think this syntax tree is the wrong shape, but using the right shape causes the simplifier to fail
                            raiseEventParameters.Select(x => SyntaxFactory.IdentifierName(x.Identifier.Identifier))
                                .CreateVbArgList()
                        );
                    raiseEventAccessor = raiseEventAccessor.WithStatements(
                        SyntaxFactory.SingletonList(
                            (StatementSyntax)SyntaxFactory.ExpressionStatement(invocationExpression)));
                }
            }
        }

        accessors.Add(raiseEventAccessor);
        return SyntaxFactory.EventBlock(stmt, SyntaxFactory.List(accessors));
    }

    /// <summary>
    /// The accessor may also assign locals and unrelated members (a counter), only one holding the event's delegate can be raised.
    /// VB only raises an event declared in the same type (BC30029), so a RaiseEvent accessor can't forward to an inherited event.
    /// </summary>
    private static bool IsRaisableFrom(ISymbol assigned, ISymbol declaredEvent) => declaredEvent is IEventSymbol { Type: var delegateType } && assigned switch {
        IEventSymbol e => SymbolEqualityComparer.Default.Equals(e.ContainingType, declaredEvent.ContainingType) && SymbolEqualityComparer.Default.Equals(e.Type, delegateType),
        IFieldSymbol f => SymbolEqualityComparer.Default.Equals(f.Type, delegateType),
        IPropertySymbol p => SymbolEqualityComparer.Default.Equals(p.Type, delegateType),
        _ => false
    };

    /// <remarks>
    /// The RaiseEvent accessor raises the member on Me (or the type's shared one), so a member of another object can't be forwarded to.
    /// </remarks>
    private CSSyntax.IdentifierNameSyntax MemberOfThisTypeOrNull(CSSyntax.ExpressionSyntax assigned, INamedTypeSymbol thisType) =>
        assigned switch {
            CSSyntax.IdentifierNameSyntax name => name,
            CSSyntax.MemberAccessExpressionSyntax { Expression: CSSyntax.ThisExpressionSyntax, Name: CSSyntax.IdentifierNameSyntax name } => name,
            CSSyntax.MemberAccessExpressionSyntax { Name: CSSyntax.IdentifierNameSyntax name } memberAccess
                when _semanticModel.GetSymbolInfo(memberAccess.Expression).Symbol is ITypeSymbol type && thisType.InheritsFromOrEquals(type) => name,
            _ => null
        };

    private static IEnumerable<CSSyntax.ExpressionSyntax> AccessorExpressions(CSSyntax.AccessorDeclarationSyntax accessor) =>
        accessor.ExpressionBody != null
            ? accessor.ExpressionBody.Expression.Yield()
            : accessor.Body?.Statements.OfType<CSSyntax.ExpressionStatementSyntax>().Select(s => s.Expression) ?? Enumerable.Empty<CSSyntax.ExpressionSyntax>();

    public override VisualBasicSyntaxNode VisitEventFieldDeclaration(CSSyntax.EventFieldDeclarationSyntax node)
    {
        var decl = node.Declaration.Variables.Single();
        var id = _commonConversions.ConvertIdentifier(decl.Identifier);
        ConvertAndSplitAttributes(node.AttributeLists, out SyntaxList<AttributeListSyntax> attributes, out SyntaxList<AttributeListSyntax> returnAttributes);
        var declaredSymbol = _semanticModel.GetDeclaredSymbol(decl);
        var implementsClauseSyntaxOrNull = declaredSymbol == null ? null : CreateImplementsClauseSyntaxOrNull(declaredSymbol, ref id);
        return SyntaxFactory.EventStatement(
            attributes,
            CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node)),
            id,
            null,
            SyntaxFactory.SimpleAsClause(returnAttributes,
                (TypeSyntax)node.Declaration.Type.Accept(TriviaConvertingVisitor)),
            implementsClauseSyntaxOrNull);
    }
    private TypeSyntax GetTypeSyntax(ITypeSymbol typeInfo) {
        return (TypeSyntax) _vbSyntaxGenerator.TypeExpression(typeInfo);
    }

    private void ConvertAndSplitAttributes(SyntaxList<CSSyntax.AttributeListSyntax> attributeLists, out SyntaxList<AttributeListSyntax> attributes, out SyntaxList<AttributeListSyntax> returnAttributes)
    {
        var retAttr = new List<AttributeListSyntax>();
        var attr = new List<AttributeListSyntax>();

        foreach (var attrList in attributeLists) {
            var targetIdentifier = attrList.Target?.Identifier;
            if (targetIdentifier is {} ti && ti.IsKind(CS.SyntaxKind.ReturnKeyword))
                retAttr.Add((AttributeListSyntax)attrList.Accept(TriviaConvertingVisitor));
            else
                attr.Add((AttributeListSyntax)attrList.Accept(TriviaConvertingVisitor));
        }
        returnAttributes = SyntaxFactory.List(retAttr);
        attributes = SyntaxFactory.List(attr);
    }

    public override VisualBasicSyntaxNode VisitOperatorDeclaration(CSSyntax.OperatorDeclarationSyntax node)
    {
        ConvertAndSplitAttributes(node.AttributeLists, out var attributes, out var returnAttributes);
        var body = _commonConversions.ConvertBody(node.Body, node.ExpressionBody, true);
        var parameterList = (ParameterListSyntax)node.ParameterList?.Accept(TriviaConvertingVisitor);
        var firstParam = node.ParameterList?.Parameters.FirstOrDefault()
                         ?? throw new NotSupportedException("Operator overloads with no parameters aren't supported");
        var firstParameterIsString = _semanticModel.GetTypeInfo(firstParam.Type).ConvertedType.SpecialType == SpecialType.System_String;
        var stmt = SyntaxFactory.OperatorStatement(
            attributes, CommonConversions.ConvertModifiers(node.Modifiers, GetMemberContext(node)),
            SyntaxFactory.Token(ConvertOperatorDeclarationToken(CS.CSharpExtensions.Kind(node.OperatorToken), firstParameterIsString)),
            parameterList,
            SyntaxFactory.SimpleAsClause(returnAttributes, (TypeSyntax)node.ReturnType.Accept(TriviaConvertingVisitor))
        );
        return SyntaxFactory.OperatorBlock(stmt, body);
    }



    private static SyntaxKind ConvertOperatorDeclarationToken(CS.SyntaxKind syntaxKind, bool firstParameterIsString)
    {
        switch (syntaxKind) {
            case CS.SyntaxKind.PlusToken:
                return firstParameterIsString ? SyntaxKind.AmpersandToken : SyntaxKind.PlusToken;
            case CS.SyntaxKind.MinusToken:
                return SyntaxKind.MinusToken;
            case CS.SyntaxKind.ExclamationToken:
                return SyntaxKind.NotKeyword;
            case CS.SyntaxKind.AsteriskToken:
                return SyntaxKind.AsteriskToken;
            case CS.SyntaxKind.SlashToken:
                return SyntaxKind.SlashToken;
            case CS.SyntaxKind.PercentToken:
                return SyntaxKind.ModKeyword;
            case CS.SyntaxKind.LessThanLessThanToken:
                return SyntaxKind.LessThanLessThanToken;
            case CS.SyntaxKind.GreaterThanGreaterThanToken:
                return SyntaxKind.GreaterThanGreaterThanToken;
            case CS.SyntaxKind.EqualsEqualsToken:
                return SyntaxKind.EqualsToken;
            case CS.SyntaxKind.ExclamationEqualsToken:
                return SyntaxKind.LessThanGreaterThanToken;
            case CS.SyntaxKind.GreaterThanToken:
                return SyntaxKind.GreaterThanToken;
            case CS.SyntaxKind.LessThanToken:
                return SyntaxKind.LessThanToken;
            case CS.SyntaxKind.GreaterThanEqualsToken:
                return SyntaxKind.GreaterThanEqualsToken;
            case CS.SyntaxKind.LessThanEqualsToken:
                return SyntaxKind.LessThanEqualsToken;
            case CS.SyntaxKind.AmpersandToken:
                return SyntaxKind.AndKeyword;
            case CS.SyntaxKind.BarToken:
                return SyntaxKind.OrKeyword;
        }
        throw new NotSupportedException($"{nameof(syntaxKind)} of {syntaxKind} cannot be converted");
    }

    public override VisualBasicSyntaxNode VisitConversionOperatorDeclaration(CSSyntax.ConversionOperatorDeclarationSyntax node)
    {
        ConvertAndSplitAttributes(node.AttributeLists, out var attributes, out var returnAttributes);
        var body = _commonConversions.ConvertBody(node.Body, node.ExpressionBody, true);
        var parameterList = (ParameterListSyntax)node.ParameterList?.Accept(TriviaConvertingVisitor);
        var modifiers = node.GetModifiers();
        modifiers= modifiers.Add(node.ImplicitOrExplicitKeyword);
        var stmt = SyntaxFactory.OperatorStatement(
            attributes, CommonConversions.ConvertModifiers(modifiers, GetMemberContext(node)),
            SyntaxFactory.Token(SyntaxKind.CTypeKeyword),
            parameterList,
            SyntaxFactory.SimpleAsClause(returnAttributes, (TypeSyntax)node.Type.Accept(TriviaConvertingVisitor))
        );
        return SyntaxFactory.OperatorBlock(stmt, body);
    }

    public override VisualBasicSyntaxNode VisitParameterList(CSSyntax.ParameterListSyntax node)
    {
        return SyntaxFactory.ParameterList(SyntaxFactory.SeparatedList(node.Parameters.Select(p => (ParameterSyntax)p.Accept(TriviaConvertingVisitor))));
    }

    public override VisualBasicSyntaxNode VisitBracketedParameterList(CSSyntax.BracketedParameterListSyntax node)
    {
        return SyntaxFactory.ParameterList(SyntaxFactory.SeparatedList(node.Parameters.Select(p => (ParameterSyntax)p.Accept(TriviaConvertingVisitor))));
    }

    public override VisualBasicSyntaxNode VisitTupleType(CSSyntax.TupleTypeSyntax node)
    {
        var elements = node.Elements.Select(e => (TupleElementSyntax)e.Accept(TriviaConvertingVisitor));
        return SyntaxFactory.TupleType(SyntaxFactory.SeparatedList(elements));
    }

    public override VisualBasicSyntaxNode VisitTupleElement(CSSyntax.TupleElementSyntax node)
    {
        var type = (TypeSyntax)node.Type.Accept(TriviaConvertingVisitor);
        var names = node.Parent is CSSyntax.TupleTypeSyntax tupleType ? tupleType.Elements.Select(e => e.Identifier.ValueText).ToList() : new List<string> { node.Identifier.ValueText };
        if (node.Identifier.IsKind(CS.SyntaxKind.None) || !VbTupleElementNames.IsValid(names, names.IndexOf(node.Identifier.ValueText))) {
            return SyntaxFactory.TypedTupleElement(type);
        }
        return SyntaxFactory.NamedTupleElement(_commonConversions.ConvertIdentifier(node.Identifier), SyntaxFactory.SimpleAsClause(type));
    }

    public override VisualBasicSyntaxNode VisitTupleExpression(CSSyntax.TupleExpressionSyntax node)
    {
        var names = node.Arguments.Select(a => a.NameColon?.Name.Identifier.ValueText).ToList();
        var args = node.Arguments.Select((a, position) => {
            var expr = (ExpressionSyntax)a.Expression.Accept(TriviaConvertingVisitor);
            var name = a.NameColon == null || !VbTupleElementNames.IsValid(names, position) ? null
                : SyntaxFactory.NameColonEquals(SyntaxFactory.IdentifierName(_commonConversions.ConvertIdentifier(a.NameColon.Name.Identifier)));
            return SyntaxFactory.SimpleArgument(name, expr);
        });
        return SyntaxFactory.TupleExpression(SyntaxFactory.SeparatedList(args));
    }

    public override VisualBasicSyntaxNode VisitParenthesizedVariableDesignation(CSSyntax.ParenthesizedVariableDesignationSyntax node)
    {
        return SyntaxFactory.IdentifierName(CommonConversions.GetTupleName(node));
    }

    public override VisualBasicSyntaxNode VisitParameter(CSSyntax.ParameterSyntax node)
    {
        var id = _commonConversions.ConvertIdentifier(node.Identifier);
        var returnType = (TypeSyntax)node.Type?.Accept(TriviaConvertingVisitor);
        EqualsValueSyntax @default = null;
        if (node.Default != null) {
            @default = SyntaxFactory.EqualsValue((ExpressionSyntax)node.Default?.Value.Accept(TriviaConvertingVisitor));
        } else if (_inheritedParameterDefaults.InheritedDefaultOrNull(_semanticModel.GetDeclaredSymbol(node) as IParameterSymbol) is { } inheritedDefault) {
            @default = SyntaxFactory.EqualsValue(inheritedDefault);
        }
        AttributeListSyntax[] newAttributes;
        // VB marks an extension method with <Extension> on the method (see VisitMethodDeclaration), not on its first parameter
        var parameterModifiers = node.Modifiers.Where(m => !m.IsKind(CS.SyntaxKind.ThisKeyword)).ToList();
        if (_semanticModel.GetDeclaredSymbol(node) is IParameterSymbol parameterSymbol && DelegateParamsArguments.IsDeclaredAsPlainArray(parameterSymbol)) {
            parameterModifiers.RemoveAll(m => m.IsKind(CS.SyntaxKind.ParamsKeyword));
        }
        var modifiers = CommonConversions.ConvertModifiers(parameterModifiers, TokenContext.Local);
        if (modifiers.Count == 0 && returnType != null) {
            newAttributes = Array.Empty<AttributeListSyntax>();
        } else if (node.Modifiers.Any(CS.SyntaxKind.OutKeyword)) {
            newAttributes = new[] {
                SyntaxFactory.AttributeList(
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.Attribute(SyntaxFactory.ParseTypeName("Out"))
                    )
                )
            };
            _extraImports.Add(nameof(System) + "." + nameof(System.Runtime) + "." + nameof(System.Runtime.InteropServices));
        } else {
            newAttributes = Array.Empty<AttributeListSyntax>();
        }
        if (@default != null) {
            modifiers = modifiers.Add(SyntaxFactory.Token(SyntaxKind.OptionalKeyword));
        }
        return SyntaxFactory.Parameter(
            SyntaxFactory.List(newAttributes.Concat(node.AttributeLists.Select(a => (AttributeListSyntax)a.Accept(TriviaConvertingVisitor)))),
            modifiers,
            SyntaxFactory.ModifiedIdentifier(id),
            returnType == null ? null : SyntaxFactory.SimpleAsClause(returnType),
            @default
        );
    }

    #endregion

    #region Expressions

    public override VisualBasicSyntaxNode VisitLiteralExpression(CSSyntax.LiteralExpressionSyntax node)
    {
        if (node.IsKind(CS.SyntaxKind.DefaultLiteralExpression)) {
            var defaultValue = node.OutermostParenthesizedOrNullForgivingOrSelf();
            bool getsItsTypeAnyway = defaultValue.Parent is CSSyntax.CastExpressionSyntax || IsPassedToMember(defaultValue) && !VbMayHaveOtherMemberToCall(defaultValue);
            return getsItsTypeAnyway ? VisualBasicSyntaxFactory.NothingExpression : CreateTypedNothing(defaultValue);
        }

        if (node.IsKind(CS.SyntaxKind.NullLiteralExpression)) {
            return ConvertNullLiteral(node);
        }

        if (node.IsKind(CS.SyntaxKind.StringLiteralExpression) && CS.CSharpExtensions.IsVerbatimStringLiteral(node.Token) && (int)LanguageVersion >= 14) {
            return SyntaxFactory.StringLiteralExpression(
                SyntaxFactory.StringLiteralToken(
                    node.Token.Text.Substring(1),
                    (string)node.Token.Value
                )
            );
        }

        return _commonConversions.Literal(node.Token.Value, node.Token.Text);
    }

    public override VisualBasicSyntaxNode VisitInterpolatedStringExpression(CSSyntax.InterpolatedStringExpressionSyntax node)
    {
        return SyntaxFactory.InterpolatedStringExpression(node.Contents.Select(c => (InterpolatedStringContentSyntax)c.Accept(TriviaConvertingVisitor)).ToArray());
    }

    public override VisualBasicSyntaxNode VisitInterpolatedStringText(CSSyntax.InterpolatedStringTextSyntax node)
    {
        return SyntaxFactory.InterpolatedStringText(SyntaxFactory.InterpolatedStringTextToken(ConvertUserText(node.TextToken), node.TextToken.ValueText));
    }

    public override VisualBasicSyntaxNode VisitCheckedExpression(CheckedExpressionSyntax node)
    {
        var inputWasChecked = node.Keyword.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.CheckedKeyword);
        var innerExpression = node.Expression.Accept(TriviaConvertingVisitor);
        if (_outputWillBeOverflowChecked == inputWasChecked) return innerExpression;

        return innerExpression.WithAdditionalAnnotations(new SyntaxAnnotation(AnnotationConstants.ConversionErrorAnnotationKind,
            $"WARNING: Expression at character {node.FullSpan.Start} contained the {node.Keyword} keyword before conversion"));
    }

    private static string ConvertUserText(SyntaxToken token)
    {
        if (CS.CSharpExtensions.IsVerbatimStringLiteral(token)) return token.Text;
        return token.ValueText.Replace("\"", "\"\"");
    }
    private static string ConvertUserFormatText(SyntaxToken token)
    {
        if (CS.CSharpExtensions.IsVerbatimStringLiteral(token)) return token.Text;
        return token.ValueText.Replace("\\\\", "\\");
    }

    public override VisualBasicSyntaxNode VisitInterpolation(CSSyntax.InterpolationSyntax node)
    {
        return SyntaxFactory.Interpolation(SyntaxFactory.Token(SyntaxKind.OpenBraceToken), (ExpressionSyntax) node.Expression.Accept(TriviaConvertingVisitor), (InterpolationAlignmentClauseSyntax) node.AlignmentClause?.Accept(TriviaConvertingVisitor), (InterpolationFormatClauseSyntax) node.FormatClause?.Accept(TriviaConvertingVisitor), SyntaxFactory.Token(SyntaxKind.CloseBraceToken));
    }

    public override VisualBasicSyntaxNode VisitInterpolationFormatClause(CSSyntax.InterpolationFormatClauseSyntax node)
    {
        SyntaxToken formatStringToken = SyntaxFactory.InterpolatedStringTextToken(SyntaxTriviaList.Empty,
            ConvertUserFormatText(node.FormatStringToken), node.FormatStringToken.ValueText, SyntaxTriviaList.Empty);
        return SyntaxFactory.InterpolationFormatClause(SyntaxFactory.Token(SyntaxKind.ColonToken), formatStringToken);
    }

    public override VisualBasicSyntaxNode VisitInterpolationAlignmentClause(CSSyntax.InterpolationAlignmentClauseSyntax node)
    {
        return SyntaxFactory.InterpolationAlignmentClause(SyntaxFactory.Token(SyntaxKind.CommaToken), (ExpressionSyntax)node.Value.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitParenthesizedExpression(CSSyntax.ParenthesizedExpressionSyntax node)
    {
        // A typed Nothing that must stay isn't simplified, so neither would the parentheses around it be
        if (IsNullLiteral(node.Expression)) return node.Expression.Accept(TriviaConvertingVisitor);
        return node.Expression.Accept(TriviaConvertingVisitor)
            .TypeSwitch<VisualBasicSyntaxNode, AssignmentStatementSyntax, CTypeExpressionSyntax, TryCastExpressionSyntax, ExpressionSyntax, VisualBasicSyntaxNode>(
                statement => {
                    var subOrFunctionHeader = SyntaxFactory.LambdaHeader(
                        SyntaxKind.FunctionLambdaHeader,
                        SyntaxFactory.Token(SyntaxKind.FunctionKeyword)
                    ).WithParameterList(SyntaxFactory.ParameterList());
                    var multiLineFunctionLambdaExpression = SyntaxFactory.MultiLineFunctionLambdaExpression(
                        subOrFunctionHeader,
                        new SyntaxList<StatementSyntax>(new StatementSyntax[] {
                            statement,
                            SyntaxFactory.ReturnStatement(statement.Left)
                        }),
                        SyntaxFactory.EndFunctionStatement()
                    );
                    return SyntaxFactory.InvocationExpression(multiLineFunctionLambdaExpression, SyntaxFactory.ArgumentList());
                },
                cTypeExpression => cTypeExpression,
                tryCastExpression => tryCastExpression,
                expression => SyntaxFactory.ParenthesizedExpression(expression)
            );
    }

    public override VisualBasicSyntaxNode VisitPrefixUnaryExpression(CSSyntax.PrefixUnaryExpressionSyntax node)
    {
        var kind = CS.CSharpExtensions.Kind(node).ConvertToken(TokenContext.Local);
        if (kind == SyntaxKind.AddAssignmentStatement || kind == SyntaxKind.SubtractAssignmentStatement) {
            string operatorName;
            if (kind == SyntaxKind.AddAssignmentStatement)
                operatorName = "Increment";
            else
                operatorName = "Decrement";
            return SyntaxFactory.InvocationExpression(
                SyntaxFactory.ParseName(GetQualifiedName(nameof(System), nameof(System.Threading), nameof(Interlocked), operatorName)),
                ExpressionSyntaxExtensions.CreateArgList((ExpressionSyntax)node.Operand.Accept(TriviaConvertingVisitor))
            );
        }
        var operand = (ExpressionSyntax)node.Operand.Accept(TriviaConvertingVisitor);
        return _nativeIntegerOperators.ConvertUnaryOrNull(node, operand)
               ?? SyntaxFactory.UnaryExpression(kind, SyntaxFactory.Token(kind.GetExpressionOperatorTokenKind()), operand);
    }
    private static string GetQualifiedName(params string[] names) {
        return names.Aggregate((seed, current) => seed + '.' + current);
    }

    public override VisualBasicSyntaxNode VisitAssignmentExpression(CSSyntax.AssignmentExpressionSyntax node)
    {
        var left = (ExpressionSyntax)node.Left.Accept(TriviaConvertingVisitor);
        var right = (ExpressionSyntax)node.Right.Accept(TriviaConvertingVisitor);
        if (node.IsKind(CS.SyntaxKind.CoalesceAssignmentExpression)) {
            return ConvertCoalesceAssignment(node, left, right);
        }
        if (IsReturnValueDiscarded(node)) {
            if (_semanticModel.GetTypeInfo(node.Right).ConvertedType.IsDelegateType() && node.OperatorToken.IsKind(CS.SyntaxKind.PlusEqualsToken, CS.SyntaxKind.MinusEqualsToken)) {
                if (_semanticModel.GetSymbolInfo(node.Left).Symbol?.Kind != SymbolKind.Event) {
                    if (CanCombineDelegates(node)) return CombineDelegates(node, left, right);
                } else {
                    if (node.OperatorToken.IsKind(CS.SyntaxKind.PlusEqualsToken)) {
                        return SyntaxFactory.AddHandlerStatement(left, right);
                    }
                    if (node.OperatorToken.IsKind(CS.SyntaxKind.MinusEqualsToken)) {
                        return SyntaxFactory.RemoveHandlerStatement(left, right);
                    }
                }
            }
            return MakeAssignmentStatement(node, left, right);
        }
        if (node.Parent is CSSyntax.ForStatementSyntax) {
            return MakeAssignmentStatement(node, left, right);
        }
        if (node.Parent.IsParentKind(CS.SyntaxKind.CoalesceExpression)) {
            return MakeAssignmentStatement(node, left, right);
        }
        if (node.Parent is CSSyntax.InitializerExpressionSyntax) {
            if (node.Left is CSSyntax.ImplicitElementAccessSyntax) {
                return SyntaxFactory.CollectionInitializer(
                    SyntaxFactory.SeparatedList(new[] { left, right })
                );
            }

            return SyntaxFactory.NamedFieldInitializer((IdentifierNameSyntax)left, right);
        }
        return CreateInlineAssignmentExpression(left, right, GetStructOrClassSymbol(node));
    }

    /// <remarks>
    /// VB has no operator for this (BC30452), and Delegate.Combine evaluates the assigned expression twice. So outside an event accessor,
    /// one that may have side effects is left as an operator for the user to resolve, as is one whose value a lambda returns.
    /// A property getter is assumed to have none, so that Settings.Current.Changed += handler is converted.
    /// </remarks>
    private bool CanCombineDelegates(CSSyntax.AssignmentExpressionSyntax node)
    {
        if (node.GetAncestor<CSSyntax.AccessorDeclarationSyntax>() is { } accessor && accessor.IsKind(CS.SyntaxKind.AddAccessorDeclaration, CS.SyntaxKind.RemoveAccessorDeclaration)) return true;
        return _semanticModel.GetTypeInfo(node.Left).Type.IsDelegateType() &&
            !(node.Parent is CSSyntax.SimpleLambdaExpressionSyntax lambda && !_commonConversions.ReturnsVoid(lambda)) &&
            node.Left.DescendantNodesAndSelf().All(n => n is CSSyntax.SimpleNameSyntax or CSSyntax.MemberAccessExpressionSyntax or CSSyntax.InstanceExpressionSyntax
                or CSSyntax.ElementAccessExpressionSyntax or CSSyntax.BracketedArgumentListSyntax or CSSyntax.ArgumentSyntax or CSSyntax.LiteralExpressionSyntax or CSSyntax.TypeSyntax or CSSyntax.TypeArgumentListSyntax);
    }

    private StatementSyntax CombineDelegates(CSSyntax.AssignmentExpressionSyntax node, ExpressionSyntax left, ExpressionSyntax right)
    {
        // A lambda or AddressOf has no type of its own, so converting it to a parameter of type Delegate fails or creates another delegate type
        var untyped = right.SkipIntoParens() is CTypeExpressionSyntax cast ? cast.Expression.SkipIntoParens() : right.SkipIntoParens();
        if (untyped is Microsoft.CodeAnalysis.VisualBasic.Syntax.LambdaExpressionSyntax || untyped.IsKind(SyntaxKind.AddressOfExpression)) {
            right = SyntaxFactory.ObjectCreationExpression(default, GetTypeSyntax(_semanticModel.GetTypeInfo(node.Right).ConvertedType), ExpressionSyntaxExtensions.CreateArgList(untyped), null);
        }
        var delegateMethod = MemberAccess("[Delegate]", node.OperatorToken.IsKind(CS.SyntaxKind.PlusEqualsToken) ? "Combine" : "Remove");
        return SyntaxFactory.SimpleAssignmentStatement(left, SyntaxFactory.InvocationExpression(delegateMethod, ExpressionSyntaxExtensions.CreateArgList(left, right)));
    }

    private static MemberAccessExpressionSyntax MemberAccess(params string[] nameParts)
    {
        MemberAccessExpressionSyntax lhs = null;
        foreach (var namePart in nameParts.Skip(1)) {
            lhs = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                lhs ?? (ExpressionSyntax) SyntaxFactory.IdentifierName(nameParts[0]), SyntaxFactory.Token(SyntaxKind.DotToken),
                SyntaxFactory.IdentifierName(namePart)
            );
        }

        return lhs;
    }

    /// <summary>
    /// <c>a ??= b</c> evaluates and assigns b only when a is null, and its value is a afterwards
    /// (https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/null-coalescing-operator); VB has no such operator.
    /// The VB form reads the target twice, so a target whose evaluation could have side effects is not supported.
    /// </summary>
    private VisualBasicSyntaxNode ConvertCoalesceAssignment(CSSyntax.AssignmentExpressionSyntax node, ExpressionSyntax left, ExpressionSyntax right)
    {
        if (!CanEvaluateTwice(node.Left)) {
            throw new NotSupportedException("A ??= whose target may have side effects is not supported");
        }
        if (IsCoalesceAssignmentValueDiscarded(node)) {
            return SyntaxFactory.SingleLineIfStatement(
                SyntaxFactory.IsExpression(left, VisualBasicSyntaxFactory.NothingExpression),
                SyntaxFactory.SingletonList<StatementSyntax>(SyntaxFactory.SimpleAssignmentStatement(left, right)),
                null);
        }
        if (!IsVariable(node.Left)) {
            throw new NotSupportedException("A ??= on a property or indexer whose value is used is not supported");
        }
        ExpressionSyntax assigned = CreateInlineAssignmentExpression(left, right, GetStructOrClassSymbol(node));
        if (IsNullableValueTypeUnwrapped(node)) {
            assigned = SyntaxFactory.SimpleMemberAccessExpression(assigned, SyntaxFactory.IdentifierName(nameof(Nullable<int>.Value)));
        }
        return SyntaxFactory.BinaryConditionalExpression(left, assigned);
    }

    private bool IsCoalesceAssignmentValueDiscarded(CSSyntax.AssignmentExpressionSyntax node) =>
        node.Parent switch {
            CSSyntax.AnonymousFunctionExpressionSyntax lambda => _semanticModel.GetSymbolInfo(lambda).Symbol is IMethodSymbol function && CommonConversions.ReturnsNoValue(function),
            CSSyntax.ArrowExpressionClauseSyntax arrow => _semanticModel.GetDeclaredSymbol(arrow.Parent) is IMethodSymbol member && CommonConversions.ReturnsNoValue(member),
            _ => IsReturnValueDiscarded(node)
        };

    /// <remarks>
    /// With a nullable value type target and a value of its underlying type, C# gives the underlying type (e.g. int for an int? target),
    /// while VB's If would give the nullable type.
    /// </remarks>
    private bool IsNullableValueTypeUnwrapped(CSSyntax.AssignmentExpressionSyntax node) =>
        _semanticModel.GetTypeInfo(node.Left).Type.IsNullable() && _semanticModel.GetTypeInfo(node).Type is { } type && !type.IsNullable();

    /// <summary>
    /// The same location without side effects: locals, parameters, fields, types, this and base along the way,
    /// a property only as the accessed member, and constant or local indices.
    /// </summary>
    private bool CanEvaluateTwice(CSSyntax.ExpressionSyntax target) =>
        target switch {
            CSSyntax.ParenthesizedExpressionSyntax parenthesized => CanEvaluateTwice(parenthesized.Expression),
            CSSyntax.ElementAccessExpressionSyntax elementAccess => IsRepeatableReceiver(elementAccess.Expression)
                && elementAccess.ArgumentList.Arguments.All(a => _semanticModel.GetConstantValue(a.Expression).HasValue || SymbolOf(a.Expression) is ILocalSymbol or IParameterSymbol),
            CSSyntax.MemberAccessExpressionSyntax memberAccess => IsRepeatableReceiver(memberAccess.Expression) && SymbolOf(memberAccess) is IFieldSymbol or IPropertySymbol,
            CSSyntax.SimpleNameSyntax => SymbolOf(target) is ILocalSymbol or IParameterSymbol or IFieldSymbol or IPropertySymbol,
            _ => false
        };

    /// <remarks>
    /// The value form passes the target ByRef after reading it, and VB reads a property passed ByRef once more,
    /// so only a variable keeps C#'s single read.
    /// </remarks>
    private bool IsVariable(CSSyntax.ExpressionSyntax target) =>
        target switch {
            CSSyntax.ParenthesizedExpressionSyntax parenthesized => IsVariable(parenthesized.Expression),
            CSSyntax.ElementAccessExpressionSyntax elementAccess => _semanticModel.GetTypeInfo(elementAccess.Expression).Type is IArrayTypeSymbol,
            _ => SymbolOf(target) is ILocalSymbol or IParameterSymbol or IFieldSymbol
        };

    private bool IsRepeatableReceiver(CSSyntax.ExpressionSyntax receiver) =>
        receiver switch {
            CSSyntax.ThisExpressionSyntax or CSSyntax.BaseExpressionSyntax or CSSyntax.PredefinedTypeSyntax => true,
            CSSyntax.ParenthesizedExpressionSyntax parenthesized => IsRepeatableReceiver(parenthesized.Expression),
            CSSyntax.MemberAccessExpressionSyntax memberAccess => SymbolOf(memberAccess) is INamespaceOrTypeSymbol
                || IsRepeatableReceiver(memberAccess.Expression) && SymbolOf(memberAccess) is IFieldSymbol,
            CSSyntax.NameSyntax name => SymbolOf(name) is ILocalSymbol or IParameterSymbol or IFieldSymbol or INamespaceOrTypeSymbol,
            _ => false
        };

    private ISymbol SymbolOf(CSSyntax.ExpressionSyntax expression) => _semanticModel.GetSymbolInfo(expression).Symbol;

    private ExpressionSyntax CreateInlineAssignmentExpression(ExpressionSyntax left, ExpressionSyntax right, INamedTypeSymbol containingType)
    {
        _cSharpHelperMethodDefinition.AddAssignMethod(containingType);
        return SyntaxFactory.InvocationExpression(
            SyntaxFactory.IdentifierName(CSharpHelperMethodDefinition.QualifiedInlineAssignMethodName),
            ExpressionSyntaxExtensions.CreateArgList(left, right)
        );
    }

    /// <remarks>
    /// C#'s null-forgiving operator only silences nullable warnings and has no effect at run time, so its operand is converted alone.
    /// https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/null-forgiving
    /// </remarks>
    public override VisualBasicSyntaxNode VisitPostfixUnaryExpression(CSSyntax.PostfixUnaryExpressionSyntax node)
    {
        if (node.IsKind(CS.SyntaxKind.SuppressNullableWarningExpression)) {
            return node.Operand.Accept(TriviaConvertingVisitor);
        }

        var kind = CS.CSharpExtensions.Kind(node).ConvertToken(TokenContext.Local);
        if (IsReturnValueDiscarded(node)) {
            return SyntaxFactory.AssignmentStatement(CS.CSharpExtensions.Kind(node).ConvertToken(TokenContext.Local),
                (ExpressionSyntax)node.Operand.Accept(TriviaConvertingVisitor),
                SyntaxFactory.Token(kind.GetExpressionOperatorTokenKind()), _commonConversions.Literal(1)
            );
        }

        string operatorName, minMax;
        SyntaxKind op;
        if (kind == SyntaxKind.AddAssignmentStatement) {
            operatorName = "Increment";
            minMax = "Min";
            op = SyntaxKind.SubtractExpression;
        } else {
            operatorName = "Decrement";
            minMax = "Max";
            op = SyntaxKind.AddExpression;
        }
        return SyntaxFactory.InvocationExpression(
            SyntaxFactory.ParseName(GetQualifiedName(nameof(System), nameof(Math), minMax)),
            new ExpressionSyntax[] {
                SyntaxFactory.InvocationExpression(
                    SyntaxFactory.ParseName(GetQualifiedName(nameof(System), nameof(System.Threading), nameof(Interlocked), operatorName)),
                    ExpressionSyntaxExtensions.CreateArgList((ExpressionSyntax)node.Operand.Accept(TriviaConvertingVisitor))
                ),
                SyntaxFactory.BinaryExpression(op, (ExpressionSyntax)node.Operand.Accept(TriviaConvertingVisitor), SyntaxFactory.Token(op.GetExpressionOperatorTokenKind()), _commonConversions.Literal(1))
            }.CreateVbArgList()
        );
    }

    private bool IsReturnValueDiscarded(CSSyntax.ExpressionSyntax node)
    {
        return node.Parent is CSSyntax.ParenthesizedLambdaExpressionSyntax ples && _commonConversions.ReturnsVoid(ples) ||
               node.Parent is CSSyntax.ExpressionStatementSyntax ||
               node.Parent is CSSyntax.SimpleLambdaExpressionSyntax ||
               node.Parent is CSSyntax.ForStatementSyntax ||
               node.Parent is CSSyntax.ArrowExpressionClauseSyntax { Parent: var member } && _semanticModel.GetDeclaredSymbol(member) is IMethodSymbol { ReturnsVoid: true };
    }

    private AssignmentStatementSyntax MakeAssignmentStatement(CSSyntax.AssignmentExpressionSyntax node, ExpressionSyntax left, ExpressionSyntax right)
    {
        if (_nativeIntegerOperators.ConvertCompoundAssignmentValueOrNull(node, left, right) is { } nativeIntegerValue) {
            return SyntaxFactory.SimpleAssignmentStatement(left, nativeIntegerValue);
        }
        var kind = CS.CSharpExtensions.Kind(node).ConvertToken(TokenContext.Local);
        if (node.IsKind(CS.SyntaxKind.AndAssignmentExpression, CS.SyntaxKind.OrAssignmentExpression, CS.SyntaxKind.ExclusiveOrAssignmentExpression, CS.SyntaxKind.ModuloAssignmentExpression)) {
            return SyntaxFactory.SimpleAssignmentStatement(
                left,
                SyntaxFactory.BinaryExpression(
                    kind,
                    left,
                    SyntaxFactory.Token(kind.GetExpressionOperatorTokenKind()),
                    right
                )
            );
        }
        return SyntaxFactory.AssignmentStatement(
            kind,
            left,
            SyntaxFactory.Token(kind.GetExpressionOperatorTokenKind()),
            right
        );
    }

    public override VisualBasicSyntaxNode VisitInvocationExpression(CSSyntax.InvocationExpressionSyntax node)
    {
        if (node.IsNameOf(_semanticModel)) {
            var argument = node.ArgumentList.Arguments.Single().Expression;
            var convertedExpression = (ExpressionSyntax)argument.Accept(TriviaConvertingVisitor);
            if (convertedExpression is UnaryExpressionSyntax ues) {
                // Don't wrap nameof operand in "AddressOf" if it's a method
                convertedExpression = ues.Operand;
            }
            return SyntaxFactory.NameOfExpression(convertedExpression);
        }

        if (TryCreateRaiseEventStatement(node.Expression, node.ArgumentList, out VisualBasicSyntaxNode visitInvocationExpression)) {
            return visitInvocationExpression;
        }

        var vbEventExpression = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        var argumentListSyntax = (ArgumentListSyntax)node.ArgumentList.Accept(TriviaConvertingVisitor);
        return SyntaxFactory.InvocationExpression(vbEventExpression, argumentListSyntax);
    }

    private bool TryCreateRaiseEventStatement(CSSyntax.ExpressionSyntax invokedCsExpression,
        CSSyntax.ArgumentListSyntax argumentListSyntax, out VisualBasicSyntaxNode visitInvocationExpression)
    {
        if (invokedCsExpression is CSSyntax.MemberAccessExpressionSyntax csMemberAccess &&
            IsInvokeIdentifier(csMemberAccess.Name)) {
            invokedCsExpression = csMemberAccess.Expression;
        }

        if (_commonConversions.IsEventHandlerIdentifier(invokedCsExpression))
        {
            var expressionSyntax = (ExpressionSyntax)invokedCsExpression.Accept(TriviaConvertingVisitor);
            var identifierNameSyntax = GetIdentifierNameFromName(expressionSyntax);
            var argumentList = (ArgumentListSyntax)argumentListSyntax.Accept(TriviaConvertingVisitor);
            visitInvocationExpression = SyntaxFactory.RaiseEventStatement(identifierNameSyntax, argumentList);
            return true;
        }

        visitInvocationExpression = null;
        return false;
    }

    private IdentifierNameSyntax GetIdentifierNameFromName(ExpressionSyntax expressionSyntax)
    {
        switch (expressionSyntax)
        {
            case IdentifierNameSyntax simpleName:
                return simpleName;
            case MemberAccessExpressionSyntax memberAccess:
                return GetIdentifierNameFromName(memberAccess.Name);
            default:
                throw new NotSupportedException(
                    $"Cannot get SimpleNameSyntax from {expressionSyntax.Kind()}:\r\n{expressionSyntax}");
        }
    }

    public override VisualBasicSyntaxNode VisitConditionalExpression(CSSyntax.ConditionalExpressionSyntax node)
    {
        return SyntaxFactory.TernaryConditionalExpression(
            (ExpressionSyntax)node.Condition.Accept(TriviaConvertingVisitor),
            (ExpressionSyntax)node.WhenTrue.Accept(TriviaConvertingVisitor),
            (ExpressionSyntax)node.WhenFalse.Accept(TriviaConvertingVisitor)
        );
    }

    public override VisualBasicSyntaxNode VisitConditionalAccessExpression(CSSyntax.ConditionalAccessExpressionSyntax node)
    {
        if (node.WhenNotNull is CSSyntax.InvocationExpressionSyntax invocation && TryCreateRaiseEventStatement(node.Expression, invocation.ArgumentList, out var raiseEventStatement)) {
            return raiseEventStatement;
        }

        return SyntaxFactory.ConditionalAccessExpression(
            (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor),
            SyntaxFactory.Token(SyntaxKind.QuestionToken),
            (ExpressionSyntax)node.WhenNotNull.Accept(TriviaConvertingVisitor)
        );
    }

    private static bool IsInvokeIdentifier(CSSyntax.SimpleNameSyntax sns)
    {
        return sns.Identifier.Value.Equals("Invoke");
    }

    public override VisualBasicSyntaxNode VisitMemberAccessExpression(CSSyntax.MemberAccessExpressionSyntax node)
    {
        return WrapTypedNameIfNecessary(SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor),
            SyntaxFactory.Token(SyntaxKind.DotToken),
            (SimpleNameSyntax)node.Name.Accept(TriviaConvertingVisitor)
        ), node);
    }

    public override VisualBasicSyntaxNode VisitImplicitElementAccess(CSSyntax.ImplicitElementAccessSyntax node)
    {
        if (node.ArgumentList.Arguments.Count > 1)
            throw new NotSupportedException("ImplicitElementAccess can only have one argument!");
        return node.ArgumentList.Arguments[0].Expression.Accept(TriviaConvertingVisitor);
    }

    public override VisualBasicSyntaxNode VisitElementAccessExpression(CSSyntax.ElementAccessExpressionSyntax node)
    {
        var receiver = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        var indexerName = IndexerNameForAccessOrNull(node, node.Expression);
        return SyntaxFactory.InvocationExpression(
            indexerName == null ? receiver : SyntaxFactory.SimpleMemberAccessExpression(receiver, SyntaxFactory.IdentifierName(indexerName.Value)),
            (ArgumentListSyntax)node.ArgumentList.Accept(TriviaConvertingVisitor)
        );
    }

    public override VisualBasicSyntaxNode VisitElementBindingExpression(CSSyntax.ElementBindingExpressionSyntax node)
    {
        var conditionalAccess = node.Ancestors().OfType<CSSyntax.ConditionalAccessExpressionSyntax>().First(a => a.WhenNotNull.Span.Contains(node.Span));
        var indexerName = IndexerNameForAccessOrNull(node, conditionalAccess.Expression);
        return SyntaxFactory.InvocationExpression(
            indexerName == null ? null : SyntaxFactory.SimpleMemberAccessExpression(SyntaxFactory.IdentifierName(indexerName.Value)),
            (ArgumentListSyntax)node.ArgumentList.Accept(TriviaConvertingVisitor)
        );
    }

    /// <summary>
    /// VB binds a default property access to the receiver type's default property, which can be another indexer than the one C# chose,
    /// and MyBase has no default access at all (BC32027). Then the access names the indexer.
    /// </summary>
    private SyntaxToken? IndexerNameForAccessOrNull(CSSyntax.ExpressionSyntax access, CSSyntax.ExpressionSyntax receiver)
    {
        if (_semanticModel.GetSymbolInfo(access).Symbol is not IPropertySymbol { IsIndexer: true } indexer) return null;
        if (receiver is not CSSyntax.BaseExpressionSyntax) {
            var receiverType = _semanticModel.GetTypeInfo(receiver).Type;
            if (receiverType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable) receiverType = nullable.TypeArguments[0];
            if (receiverType == null || _vbMemberNames.IsReachedByDefaultAccess(indexer, receiverType)) return null;
        }
        return CommonConversions.IdentifierEscapedIfKeyword(_vbMemberNames.Of(indexer));
    }

    public override VisualBasicSyntaxNode VisitMemberBindingExpression(CSSyntax.MemberBindingExpressionSyntax node)
    {
        return SyntaxFactory.SimpleMemberAccessExpression((SimpleNameSyntax)node.Name.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitDefaultExpression(CSSyntax.DefaultExpressionSyntax node)
    {
        return CreateTypedNothing(node);
    }

    /// <summary>
    /// C# null doesn't convert to a non-nullable value type, but VB's Nothing converts to any type, and VB overload resolution
    /// prefers a value type over Object or over its Nullable, so an untyped Nothing passed to a member can pick another overload
    /// than C# did. Like a default literal, it gets the type C# gave it, and the casts that change nothing are removed after the conversion
    /// (see <see cref="VbArgumentCastReduction"/>), which needs the VB call to bind. So it gets none where there's nothing to choose between.
    /// https://learn.microsoft.com/en-us/dotnet/visual-basic/programming-guide/language-features/procedures/overload-resolution
    /// </summary>
    private VisualBasicSyntaxNode ConvertNullLiteral(CSSyntax.LiteralExpressionSyntax node)
    {
        var nullValue = node.OutermostParenthesizedOrNullForgivingOrSelf();
        var type = _semanticModel.GetTypeInfo(nullValue).ConvertedType;
        if (type is IDynamicTypeSymbol) type = _semanticModel.Compilation.ObjectType;
        var nothing = VisualBasicSyntaxFactory.NothingExpression;
        var passedValue = OutermostTupleOrSelf(nullValue);
        return IsPassedToMember(passedValue) && CanBeNamedInVb(type) && VbMayHaveOtherMemberToCall(passedValue)
            ? (VisualBasicSyntaxNode)_commonConversions.VbSyntaxGenerator.CastExpression(type, nothing) : nothing;
    }

    /// <remarks>An element of a tuple is passed where its tuple is: a tuple has no parameter for its element, though it's an ArgumentSyntax too</remarks>
    private static CSSyntax.ExpressionSyntax OutermostTupleOrSelf(CSSyntax.ExpressionSyntax value)
    {
        while (value.Parent is CSSyntax.ArgumentSyntax { Parent: CSSyntax.TupleExpressionSyntax tuple }) {
            value = tuple.OutermostParenthesizedOrNullForgivingOrSelf();
        }
        return value;
    }

    private static bool IsPassedToMember(CSSyntax.ExpressionSyntax value) =>
        value.Parent is CSSyntax.ArgumentSyntax or CSSyntax.AttributeArgumentSyntax { NameEquals: null }
        || value.Parent.IsKind(CS.SyntaxKind.CollectionInitializerExpression)
        || value.Parent.IsKind(CS.SyntaxKind.ComplexElementInitializerExpression);

    /// <summary>
    /// Whether VB could see a second member with the name of the one C# called with <paramref name="passedValue"/>: another constructor
    /// or indexer of the type, or another method that a lookup in the receiver's type finds, whose name differs at most in case
    /// (one method of a generic interface counts once for each construction that's inherited, which have different parameter types).
    /// Where that isn't worked out here, it's assumed.
    /// </summary>
    private bool VbMayHaveOtherMemberToCall(CSSyntax.ExpressionSyntax passedValue)
    {
        var call = passedValue.Parent is CSSyntax.ArgumentSyntax or CSSyntax.AttributeArgumentSyntax ? passedValue.Parent.Parent?.Parent : null;
        var collectionElement = passedValue.Parent.IsKind(CS.SyntaxKind.ComplexElementInitializerExpression) ? (CSSyntax.ExpressionSyntax)passedValue.Parent : passedValue;
        var called = call != null ? _semanticModel.GetSymbolInfo(call).Symbol : CS.CSharpExtensions.GetCollectionInitializerSymbolInfo(_semanticModel, collectionElement).Symbol;
        switch (called) {
            case IMethodSymbol { MethodKind: MethodKind.Constructor } constructor:
                return constructor.ContainingType.InstanceConstructors.Length > 1;
            case IMethodSymbol { MethodKind: MethodKind.DelegateInvoke or MethodKind.LocalFunction }:
                return false;
            case IMethodSymbol { IsExtensionMethod: true }:
                // VB sees the extension methods of the imports of the project and of every namespace block of the file, which a lookup here doesn't find
                return true;
            case IMethodSymbol method:
                var receiverTypes = GetTypesVbLooksUpMethodIn(call ?? collectionElement.Parent, method);
                return receiverTypes.Any(t => t == null || t.TypeKind is TypeKind.Error or TypeKind.Dynamic) || receiverTypes
                    .SelectMany(t => _semanticModel.LookupSymbols(passedValue.SpanStart, t, includeReducedExtensionMethods: true))
                    .Where(m => m is IMethodSymbol && CaseInsensitiveComparison.Equals(m.Name, method.Name))
                    .Distinct<ISymbol>(SymbolEqualityComparer.Default).Count() != 1;
            case IPropertySymbol when call is CSSyntax.ElementAccessExpressionSyntax elementAccess:
                return CS.CSharpExtensions.GetIndexerGroup(_semanticModel, elementAccess.Expression).Length > 1;
            default:
                return true;
        }
    }

    /// <returns>A null type where the receiver isn't worked out</returns>
    private ITypeSymbol[] GetTypesVbLooksUpMethodIn(SyntaxNode callOrCollectionInitializer, IMethodSymbol method) => callOrCollectionInitializer switch {
        CSSyntax.InvocationExpressionSyntax { Expression: CSSyntax.MemberAccessExpressionSyntax memberAccess } => new[] { _semanticModel.GetTypeInfo(memberAccess.Expression).Type },
        CSSyntax.InvocationExpressionSyntax { Expression: CSSyntax.SimpleNameSyntax } invocation =>
            new ITypeSymbol[] { _semanticModel.GetEnclosingSymbol(invocation.SpanStart)?.ContainingType, method.ContainingType },
        CSSyntax.InitializerExpressionSyntax { Parent: CSSyntax.BaseObjectCreationExpressionSyntax creation } => new[] { _semanticModel.GetTypeInfo(creation).Type },
        _ => new ITypeSymbol[] { null }
    };

    /// <remarks>
    /// VB can't name an anonymous type or a pointer, and the converter doesn't convert dynamic. A dynamic parameter is Object to VB
    /// (C# marks it with DynamicAttribute), so the caller casts to Object instead.
    /// </remarks>
    private static bool CanBeNamedInVb(ITypeSymbol type) =>
        type is not (null or IPointerTypeSymbol or IFunctionPointerTypeSymbol) && !type.ContainsAnonymousType() && !ContainsDynamic(type);

    private static bool ContainsDynamic(ITypeSymbol type) => type switch {
        IDynamicTypeSymbol => true,
        IArrayTypeSymbol array => ContainsDynamic(array.ElementType),
        INamedTypeSymbol named => named.GetAllTypeArguments().Any(ContainsDynamic),
        _ => false
    };

    private VisualBasicSyntaxNode CreateTypedNothing(CSSyntax.ExpressionSyntax node)
    {
        var nothing = VisualBasicSyntaxFactory.NothingExpression;
        return _semanticModel.GetTypeInfo(node).ConvertedType is { } t
            ? (VisualBasicSyntaxNode) _commonConversions.VbSyntaxGenerator.CastExpression(t, nothing)
            : nothing;
    }

    public override VisualBasicSyntaxNode VisitThisExpression(CSSyntax.ThisExpressionSyntax node)
    {
        return SyntaxFactory.MeExpression();
    }

    public override VisualBasicSyntaxNode VisitBaseExpression(CSSyntax.BaseExpressionSyntax node)
    {
        return SyntaxFactory.MyBaseExpression();
    }

    /// <summary>Whether this is the null literal as written, however it's wrapped: "(null)" and "null!" are the same value</summary>
    private static bool IsNullLiteral(CSSyntax.ExpressionSyntax expression)
    {
        while (true) {
            expression = expression.SkipIntoParens();
            if (expression is not CSSyntax.PostfixUnaryExpressionSyntax { RawKind: (int)CS.SyntaxKind.SuppressNullableWarningExpression } suppression) break;
            expression = suppression.Operand;
        }
        return expression.IsKind(CS.SyntaxKind.NullLiteralExpression);
    }

    public override VisualBasicSyntaxNode VisitBinaryExpression(CSSyntax.BinaryExpressionSyntax node)
    {
        var vbLeft = (ExpressionSyntax)node.Left.Accept(TriviaConvertingVisitor);
        var vbRight = (ExpressionSyntax)node.Right.Accept(TriviaConvertingVisitor);

        if (node.IsKind(CS.SyntaxKind.CoalesceExpression)) {
            return SyntaxFactory.BinaryConditionalExpression(
                vbLeft,
                vbRight
            );
        }
        if (node.IsKind(CS.SyntaxKind.AsExpression)) {
            bool isDefinitelyValueType = _semanticModel.GetTypeInfo(node).Type?.IsReferenceType == false;
            return isDefinitelyValueType
                ? SyntaxFactory.CTypeExpression(vbLeft, (TypeSyntax)vbRight)
                : SyntaxFactory.TryCastExpression(vbLeft, (TypeSyntax)vbRight);
        }
        if (node.IsKind(CS.SyntaxKind.IsExpression)) {
            return SyntaxFactory.TypeOfIsExpression(vbLeft, (TypeSyntax)vbRight);
        }

        var leftTypeInfo = _semanticModel.GetTypeInfo(node.Left);
        var leftConvertedType = leftTypeInfo.ConvertedType;
        var rightTypeInfo = _semanticModel.GetTypeInfo(node.Right);
        var rightConvertedType = rightTypeInfo.ConvertedType;

        bool isEquals = node.OperatorToken.IsKind(CS.SyntaxKind.EqualsEqualsToken);
        bool isNotEquals = node.OperatorToken.IsKind(CS.SyntaxKind.ExclamationEqualsToken);

        if (leftConvertedType.SpecialType == SpecialType.System_String && rightConvertedType.SpecialType == SpecialType.System_String && (isEquals || isNotEquals)) {
            var opEquality = SyntaxFactory.InvocationExpression(SyntaxFactory.IdentifierName(nameof(Equals)), ExpressionSyntaxExtensions.CreateArgList(vbLeft, vbRight));
            return isNotEquals ? SyntaxFactory.NotExpression(opEquality) : opEquality;
        }

        var isReferenceComparison = IsNullLiteral(node.Left) || IsNullLiteral(node.Right) ||
                                    leftConvertedType.IsReferenceType && rightConvertedType.IsReferenceType;

        if (isEquals && isReferenceComparison) {
            return SyntaxFactory.IsExpression(vbLeft, vbRight);
        }

        if (isNotEquals && isReferenceComparison) {
            return SyntaxFactory.IsNotExpression(vbLeft, vbRight);
        }

        if (_nativeIntegerOperators.ConvertBinaryOrNull(node, vbLeft, vbRight) is { } nativeIntegerOperation) {
            return nativeIntegerOperation;
        }

        var kind = CS.CSharpExtensions.Kind(node).ConvertToken(TokenContext.Local);
        if (node.IsKind(CS.SyntaxKind.AddExpression) && (leftConvertedType.SpecialType == SpecialType.System_String
                                                         || rightConvertedType.SpecialType == SpecialType.System_String)) {
            kind = SyntaxKind.ConcatenateExpression;
            if (leftTypeInfo.Type?.SpecialType != SpecialType.System_String) {
                vbLeft = InvokeMember(vbLeft, nameof(ToString));
            }
            if (rightTypeInfo.Type?.SpecialType != SpecialType.System_String) {
                vbRight = InvokeMember(vbRight, nameof(ToString));
            }
        }
        return SyntaxFactory.BinaryExpression(
            kind,
            vbLeft,
            SyntaxFactory.Token(kind.GetExpressionOperatorTokenKind()),
            vbRight
        );
    }

    private static InvocationExpressionSyntax InvokeMember(ExpressionSyntax vbLeft, string memberName)
    {
        var maes = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, vbLeft, SyntaxFactory.Token(SyntaxKind.DotToken), SyntaxFactory.IdentifierName(memberName));
        return SyntaxFactory.InvocationExpression(maes, SyntaxFactory.ArgumentList());
    }

    public override VisualBasicSyntaxNode VisitTypeOfExpression(CSSyntax.TypeOfExpressionSyntax node)
    {
        return SyntaxFactory.GetTypeExpression((TypeSyntax)node.Type.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitCastExpression(CSSyntax.CastExpressionSyntax node)
    {
        var sourceType = _semanticModel.GetTypeInfo(node.Expression).Type;
        var destType = _semanticModel.GetTypeInfo(node.Type).Type;
        var expr = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        if (destType.IsIntegralType() && sourceType.IsFractionalNumericType()) {
            expr = TruncateFractionalSource(node, expr);
        }
        Func<SyntaxKind, VisualBasicSyntaxNode> toNumber = kind => {
            if (sourceType?.SpecialType == SpecialType.System_Char)
                return SyntaxFactory.InvocationExpression(SyntaxFactory.ParseName(GetQualifiedName(nameof(Microsoft), nameof(Microsoft.VisualBasic), nameof(Microsoft.VisualBasic.Strings.AscW))), ExpressionSyntaxExtensions.CreateArgList(expr));
            return SyntaxFactory.PredefinedCastExpression(SyntaxFactory.Token(kind), expr);
        };

        switch (destType.SpecialType) {
            case SpecialType.System_Object:
                return SyntaxFactory.PredefinedCastExpression(SyntaxFactory.Token(SyntaxKind.CObjKeyword), expr);
            case SpecialType.System_Boolean:
                return SyntaxFactory.PredefinedCastExpression(SyntaxFactory.Token(SyntaxKind.CBoolKeyword), expr);
            case SpecialType.System_Char:
                return sourceType?.IsNumericType() == true
                    ? SyntaxFactory.InvocationExpression(SyntaxFactory.ParseName(GetQualifiedName(nameof(Microsoft), nameof(Microsoft.VisualBasic), nameof(Microsoft.VisualBasic.Strings.ChrW))), ExpressionSyntaxExtensions.CreateArgList(expr))
                    : SyntaxFactory.PredefinedCastExpression(SyntaxFactory.Token(SyntaxKind.CCharKeyword), expr);
            case SpecialType.System_SByte:
                return toNumber(SyntaxKind.CSByteKeyword);
            case SpecialType.System_Byte:
                return toNumber(SyntaxKind.CByteKeyword);
            case SpecialType.System_Int16:
                return toNumber(SyntaxKind.CShortKeyword);
            case SpecialType.System_UInt16:
                return toNumber(SyntaxKind.CUShortKeyword);
            case SpecialType.System_Int32:
                return toNumber(SyntaxKind.CIntKeyword);
            case SpecialType.System_UInt32:
                return toNumber(SyntaxKind.CUIntKeyword);
            case SpecialType.System_Int64:
                return toNumber(SyntaxKind.CLngKeyword);
            case SpecialType.System_UInt64:
                return toNumber(SyntaxKind.CULngKeyword);
            case SpecialType.System_Decimal:
                return toNumber(SyntaxKind.CDecKeyword);
            case SpecialType.System_Single:
                return toNumber(SyntaxKind.CSngKeyword);
            case SpecialType.System_Double:
                return toNumber(SyntaxKind.CDblKeyword);
            case SpecialType.System_String:
                return SyntaxFactory.PredefinedCastExpression(SyntaxFactory.Token(SyntaxKind.CStrKeyword), expr);
            case SpecialType.System_DateTime:
                return SyntaxFactory.PredefinedCastExpression(SyntaxFactory.Token(SyntaxKind.CDateKeyword), expr);
            default:
                return SyntaxFactory.CTypeExpression(expr, (TypeSyntax)node.Type.Accept(TriviaConvertingVisitor));
        }
    }

    /// <remarks>
    /// C# truncates towards zero when converting a fractional number to an integer, whereas VB rounds. The caller keeps the
    /// cast around the result because it fixes the type of the expression (e.g. when it is boxed); the VB simplifier
    /// removes it wherever the target type converts implicitly.
    /// A cast the C# compiler folds to a constant becomes that (already truncated) constant, since a method call can't
    /// appear in a VB constant expression.
    /// </remarks>
    private ExpressionSyntax TruncateFractionalSource(CSSyntax.CastExpressionSyntax node, ExpressionSyntax expr)
    {
        var constantValue = _semanticModel.GetConstantValue(node);
        return constantValue.HasValue
            ? _commonConversions.Literal(constantValue.Value)
            : SyntaxFactory.InvocationExpression(SyntaxFactory.ParseName(GetQualifiedName(nameof(System), nameof(Math), nameof(Math.Truncate))), ExpressionSyntaxExtensions.CreateArgList(expr));
    }

    public override VisualBasicSyntaxNode VisitObjectCreationExpression(CSSyntax.ObjectCreationExpressionSyntax node)
    {
        return SyntaxFactory.ObjectCreationExpression(
            SyntaxFactory.List<AttributeListSyntax>(),
            (TypeSyntax)node.Type.Accept(TriviaConvertingVisitor),
            (ArgumentListSyntax)node.ArgumentList?.Accept(TriviaConvertingVisitor),
            (ObjectCreationInitializerSyntax)node.Initializer?.Accept(TriviaConvertingVisitor)
        );
    }

    /// <remarks>
    /// "new(...)" takes its type from what it is assigned to, which Visual Basic cannot do, so the
    /// type the compiler settled on is written out.
    /// </remarks>
    public override VisualBasicSyntaxNode VisitImplicitObjectCreationExpression(CSSyntax.ImplicitObjectCreationExpressionSyntax node)
    {
        var typeInfo = _semanticModel.GetTypeInfo(node);
        var typeSymbol = typeInfo.Type ?? typeInfo.ConvertedType;

        if (typeSymbol == null) {
            throw new NotSupportedException("The type of an implicit object creation could not be resolved.");
        }

        return SyntaxFactory.ObjectCreationExpression(
            SyntaxFactory.List<AttributeListSyntax>(),
            (TypeSyntax)_commonConversions.VbSyntaxGenerator.TypeExpression(typeSymbol),
            (ArgumentListSyntax)node.ArgumentList?.Accept(TriviaConvertingVisitor),
            (ObjectCreationInitializerSyntax)node.Initializer?.Accept(TriviaConvertingVisitor)
        );
    }

    public override VisualBasicSyntaxNode VisitAnonymousObjectCreationExpression(CSSyntax.AnonymousObjectCreationExpressionSyntax node)
    {
        var fields = node.Initializers.Select(i => (FieldInitializerSyntax)i.Accept(TriviaConvertingVisitor)).ToArray();
        var commas = fields.Skip(1).Select(field => SyntaxFactory.Token(SyntaxFactory.TriviaList(), SyntaxKind.CommaToken, LineBreakBefore(field)));
        return SyntaxFactory.AnonymousObjectCreationExpression(
            SyntaxFactory.ObjectMemberInitializer(
                SyntaxFactory.Token(SyntaxKind.WithKeyword),
                SyntaxFactory.Token(SyntaxFactory.TriviaList(), SyntaxKind.OpenBraceToken, fields.Length > 0 ? LineBreakBefore(fields[0]) : SyntaxFactory.TriviaList()),
                SyntaxFactory.SeparatedList(fields, commas),
                SyntaxFactory.Token(SyntaxFactory.TriviaList(SyntaxFactory.EndOfLine(Environment.NewLine)), SyntaxKind.CloseBraceToken, SyntaxFactory.TriviaList()))
        );
    }

    /// <summary>
    /// A C# anonymous type is read-only and compares by the values of all its properties, but a VB one compares by its Key properties
    /// only, and by reference when it has none, so every property is a Key one, as in C#.
    /// https://learn.microsoft.com/en-us/dotnet/visual-basic/programming-guide/language-features/objects-and-classes/anonymous-types#key-properties
    /// </summary>
    public override VisualBasicSyntaxNode VisitAnonymousObjectMemberDeclarator(CSSyntax.AnonymousObjectMemberDeclaratorSyntax node)
    {
        var expression = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        var name = node.NameEquals?.Name.Identifier.ValueText ?? CS.SyntaxFacts.TryGetInferredMemberName(node.Expression);
        return expression is IdentifierNameSyntax or MemberAccessExpressionSyntax && (node.NameEquals == null || expression.TryGetInferredMemberName() == name)
            ? SyntaxFactory.InferredFieldInitializer(KeyKeywordWithoutElasticSpace(), expression)
            : NamedKeyField(CommonConversions.IdentifierEscapedIfKeyword(name), expression);
    }

    private static NamedFieldInitializerSyntax NamedKeyField(SyntaxToken name, ExpressionSyntax value)
    {
        var dotWithoutElasticTrivia = SyntaxFactory.Token(SyntaxFactory.TriviaList(), SyntaxKind.DotToken, SyntaxFactory.TriviaList());
        return SyntaxFactory.NamedFieldInitializer(KeyKeywordWithoutElasticSpace(), dotWithoutElasticTrivia, SyntaxFactory.IdentifierName(name),
            SyntaxFactory.Token(SyntaxKind.EqualsToken), value);
    }

    /// <summary>
    /// Roslyn's VB formatter starts a line at the dot of a named field initializer, and puts the closing brace on a line of its own, where
    /// the trivia around them is elastic (ElasticTriviaFormattingRule). After Key a line break before the dot is a syntax error, so Key and
    /// the dot have no elastic trivia, and the line breaks that rule would make are explicit, before Key.
    /// </summary>
    private static SyntaxTriviaList LineBreakBefore(FieldInitializerSyntax field) =>
        field is NamedFieldInitializerSyntax ? SyntaxFactory.TriviaList(SyntaxFactory.EndOfLine(Environment.NewLine)) : SyntaxFactory.TriviaList(SyntaxFactory.Space);

    private static SyntaxToken KeyKeywordWithoutElasticSpace() =>
        SyntaxFactory.Token(SyntaxFactory.TriviaList(SyntaxFactory.ElasticMarker), SyntaxKind.KeyKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space));

    public override VisualBasicSyntaxNode VisitArrayCreationExpression(CSSyntax.ArrayCreationExpressionSyntax node)
    {
        var upperBoundArguments = node.Type.RankSpecifiers.First()?.Sizes.Where(s => !(s is CSSyntax.OmittedArraySizeExpressionSyntax)).Select(
            s => _commonConversions.ReduceArrayUpperBoundExpression(s));
        var rankSpecifiers = node.Type.RankSpecifiers.Select(rs => (ArrayRankSpecifierSyntax)rs.Accept(TriviaConvertingVisitor));

        return SyntaxFactory.ArrayCreationExpression(
            SyntaxFactory.Token(SyntaxKind.NewKeyword),
            SyntaxFactory.List<AttributeListSyntax>(),
            (TypeSyntax)node.Type.ElementType.Accept(TriviaConvertingVisitor),
            upperBoundArguments.Any() ? upperBoundArguments.CreateVbArgList() : null,
            upperBoundArguments.Any() ? SyntaxFactory.List(rankSpecifiers.Skip(1)) : SyntaxFactory.List(rankSpecifiers),
            (CollectionInitializerSyntax)node.Initializer?.Accept(TriviaConvertingVisitor) ?? SyntaxFactory.CollectionInitializer()
        );
    }

    public override VisualBasicSyntaxNode VisitImplicitArrayCreationExpression(CSSyntax.ImplicitArrayCreationExpressionSyntax node)
    {
        return SyntaxFactory.CollectionInitializer(
            SyntaxFactory.SeparatedList(node.Initializer.Expressions.Select(e => (ExpressionSyntax)e.Accept(TriviaConvertingVisitor)))
        );
    }

    public override VisualBasicSyntaxNode VisitInitializerExpression(CSSyntax.InitializerExpressionSyntax node)
    {
        if (node.IsKind(CS.SyntaxKind.ObjectInitializerExpression)) {
            var expressions = node.Expressions.Select(e => e.Accept(TriviaConvertingVisitor)).ToList();
            if (expressions.OfType<FieldInitializerSyntax>().Any()) {
                return SyntaxFactory.ObjectMemberInitializer(
                    SyntaxFactory.SeparatedList(expressions.OfType<FieldInitializerSyntax>())
                );
            }

            var collectionInitializerSyntax = SyntaxFactory.CollectionInitializer(
                SyntaxFactory.SeparatedList(expressions.OfType<ExpressionSyntax>())
            );

            var isObjectCollection = node.IsParentKind(CS.SyntaxKind.ObjectCreationExpression) && _semanticModel.GetTypeInfo(node.Parent).Type?.CanSupportCollectionInitializer(_semanticModel.GetEnclosingSymbol<INamedTypeSymbol>(node.SpanStart, default)) == true;

            return isObjectCollection ? SyntaxFactory.ObjectCollectionInitializer(collectionInitializerSyntax) : collectionInitializerSyntax;
        }
        if (node.IsKind(CS.SyntaxKind.ArrayInitializerExpression))
            return SyntaxFactory.CollectionInitializer(
                SyntaxFactory.SeparatedList(node.Expressions.Select(e => (ExpressionSyntax)e.Accept(TriviaConvertingVisitor)))
            );
        if (node.IsKind(CS.SyntaxKind.CollectionInitializerExpression))
            return SyntaxFactory.ObjectCollectionInitializer(
                SyntaxFactory.CollectionInitializer(
                    SyntaxFactory.SeparatedList(node.Expressions.Select(e => (ExpressionSyntax)e.Accept(TriviaConvertingVisitor)))
                )
            );
        return SyntaxFactory.CollectionInitializer(SyntaxFactory.SeparatedList(node.Expressions.Select(e => (ExpressionSyntax)e.Accept(TriviaConvertingVisitor))));
    }

    public override VisualBasicSyntaxNode VisitAnonymousMethodExpression(CSSyntax.AnonymousMethodExpressionSyntax node)
    {
        var parameterListParameters = node.ParameterList?.Parameters ?? Enumerable.Empty<CSSyntax.ParameterSyntax>();// May have no parameter list
        return _commonConversions.ConvertLambdaExpression(node, node.Block, parameterListParameters, SyntaxFactory.TokenList(node.AsyncKeyword));
    }

    public override VisualBasicSyntaxNode VisitSimpleLambdaExpression(CSSyntax.SimpleLambdaExpressionSyntax node)
    {
        return _commonConversions.ConvertLambdaExpression(node, node.Body, new[] { node.Parameter }, SyntaxFactory.TokenList(node.AsyncKeyword));
    }

    public override VisualBasicSyntaxNode VisitParenthesizedLambdaExpression(CSSyntax.ParenthesizedLambdaExpressionSyntax node)
    {
        return _commonConversions.ConvertLambdaExpression(node, node.Body, node.ParameterList.Parameters, SyntaxFactory.TokenList(node.AsyncKeyword));
    }

    public override VisualBasicSyntaxNode VisitAwaitExpression(CSSyntax.AwaitExpressionSyntax node)
    {
        return SyntaxFactory.AwaitExpression((ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitQueryExpression(CSSyntax.QueryExpressionSyntax node)
    {
        return SyntaxFactory.QueryExpression(
            SyntaxFactory.SingletonList((QueryClauseSyntax)node.FromClause.Accept(TriviaConvertingVisitor))
                .AddRange(node.Body.Clauses.Select(c => (QueryClauseSyntax)c.Accept(TriviaConvertingVisitor)))
                .AddRange(ConvertQueryBody(node.Body))
        );
    }

    public override VisualBasicSyntaxNode VisitFromClause(CSSyntax.FromClauseSyntax node)
    {
        return SyntaxFactory.FromClause(
            SyntaxFactory.CollectionRangeVariable(SyntaxFactory.ModifiedIdentifier(_commonConversions.ConvertIdentifier(node.Identifier)),
                (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor))
        );
    }

    public override VisualBasicSyntaxNode VisitWhereClause(CSSyntax.WhereClauseSyntax node)
    {
        return SyntaxFactory.WhereClause((ExpressionSyntax)node.Condition.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitSelectClause(CSSyntax.SelectClauseSyntax node)
    {
        return SyntaxFactory.SelectClause(
            SyntaxFactory.ExpressionRangeVariable((ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor))
        );
    }

    private IEnumerable<QueryClauseSyntax> ConvertQueryBody(CSSyntax.QueryBodySyntax body)
    {
        if (body.SelectOrGroup is CSSyntax.GroupClauseSyntax && body.Continuation == null)
            throw new NotSupportedException("group by clause without into not supported in VB");
        if (body.SelectOrGroup is CSSyntax.SelectClauseSyntax) {
            yield return (QueryClauseSyntax)body.SelectOrGroup.Accept(TriviaConvertingVisitor);
        } else {
            var group = (CSSyntax.GroupClauseSyntax)body.SelectOrGroup;
            var newGroupKeyName = GeneratePlaceholder("groupByKey");
            var csGroupId = _commonConversions.ConvertIdentifier(body.Continuation.Identifier);
            var groupIdEquals = SyntaxFactory.VariableNameEquals(SyntaxFactory.ModifiedIdentifier(csGroupId));
            var aggregationRangeVariableSyntax = SyntaxFactory.AggregationRangeVariable(groupIdEquals, SyntaxFactory.GroupAggregation());
            yield return SyntaxFactory.GroupByClause(
                SyntaxFactory.SingletonSeparatedList(SyntaxFactory.ExpressionRangeVariable((ExpressionSyntax)group.GroupExpression.Accept(TriviaConvertingVisitor))),
                SyntaxFactory.SingletonSeparatedList(SyntaxFactory.ExpressionRangeVariable(SyntaxFactory.VariableNameEquals(SyntaxFactory.ModifiedIdentifier(newGroupKeyName)), (ExpressionSyntax)group.ByExpression.Accept(TriviaConvertingVisitor))),
                SyntaxFactory.SingletonSeparatedList(aggregationRangeVariableSyntax));
            if (body.Continuation.Body != null) {
                foreach (var clause in ConvertQueryBody(body.Continuation.Body)) {
                    var groupKeyAccesses = clause.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                        .Where(node => IsGroupKeyAccess(node, csGroupId)).ToArray();
                    var groupKeyFields = groupKeyAccesses.Select(access => access.Parent).OfType<InferredFieldInitializerSyntax>();
                    yield return clause.ReplaceNodes(groupKeyAccesses.Concat<SyntaxNode>(groupKeyFields), (original, _) => original is InferredFieldInitializerSyntax field
                        ? NamedKeyField(((MemberAccessExpressionSyntax)field.Expression).Name.Identifier, SyntaxFactory.IdentifierName(newGroupKeyName))
                        : SyntaxFactory.IdentifierName(newGroupKeyName));
                }
            }
        }
    }

    private static bool IsGroupKeyAccess(MemberAccessExpressionSyntax node, SyntaxToken csGroupId)
    {
        return node.Name.Identifier.Text == "Key" &&
               node.Expression is IdentifierNameSyntax ins &&
               ins.Identifier.Text == csGroupId.Text;
    }

    public override VisualBasicSyntaxNode VisitLetClause(CSSyntax.LetClauseSyntax node)
    {
        return SyntaxFactory.LetClause(
            SyntaxFactory.SingletonSeparatedList(
                SyntaxFactory.ExpressionRangeVariable(
                    SyntaxFactory.VariableNameEquals(SyntaxFactory.ModifiedIdentifier(_commonConversions.ConvertIdentifier(node.Identifier))),
                    (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor)
                )
            )
        );
    }

    public override VisualBasicSyntaxNode VisitJoinClause(CSSyntax.JoinClauseSyntax node)
    {
        var asClause = node.Type == null
            ? null
            : SyntaxFactory.SimpleAsClause((TypeSyntax)node.Type.Accept(TriviaConvertingVisitor));

        var expression = (ExpressionSyntax)node.InExpression.Accept(TriviaConvertingVisitor);
        var identifierToken = _commonConversions.ConvertIdentifier(node.Identifier);
        var identifier = SyntaxFactory.ModifiedIdentifier(identifierToken);
        var collectionRangeVariable = SyntaxFactory.CollectionRangeVariable(identifier, asClause, expression);

        var joinedVariables = SyntaxFactory.SingletonSeparatedList(collectionRangeVariable);

        var leftJoinExpression = (ExpressionSyntax)node.LeftExpression.Accept(TriviaConvertingVisitor);
        var rightJoinExpression = (ExpressionSyntax)node.RightExpression.Accept(TriviaConvertingVisitor);
        var joinCondition = SyntaxFactory.JoinCondition(leftJoinExpression, rightJoinExpression);

        var joinConditions = SyntaxFactory.SingletonSeparatedList(joinCondition);

        if (node.Into == null) return SyntaxFactory.SimpleJoinClause(joinedVariables, joinConditions);

        var variableIdToken = _commonConversions.ConvertIdentifier(node.Into.Identifier);
        var variableId = SyntaxFactory.ModifiedIdentifier(variableIdToken);
        var aggregationNameEquals = SyntaxFactory.VariableNameEquals(variableId);

        var aggregationVariable = SyntaxFactory.AggregationRangeVariable(aggregationNameEquals, SyntaxFactory.GroupAggregation());
        var aggregationVariables = SyntaxFactory.SingletonSeparatedList(aggregationVariable);

        return SyntaxFactory.GroupJoinClause(joinedVariables, joinConditions, aggregationVariables);

    }

    public override VisualBasicSyntaxNode VisitOrderByClause(CSSyntax.OrderByClauseSyntax node)
    {
        return SyntaxFactory.OrderByClause(
            SyntaxFactory.SeparatedList(node.Orderings.Select(o => (OrderingSyntax)o.Accept(TriviaConvertingVisitor)))
        );
    }

    public override VisualBasicSyntaxNode VisitOrdering(CSSyntax.OrderingSyntax node)
    {
        if (node.IsKind(CS.SyntaxKind.DescendingOrdering)) {
            return SyntaxFactory.Ordering(SyntaxKind.DescendingOrdering, (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor));
        }

        return SyntaxFactory.Ordering(SyntaxKind.AscendingOrdering, (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitArgumentList(CSSyntax.ArgumentListSyntax node)
    {
        var arguments = node.Arguments.Select(a => (ArgumentSyntax)a.Accept(TriviaConvertingVisitor)).ToList();
        return SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(_delegateParamsArguments.WithParamsInAnArray(node, arguments)));
    }

    public override VisualBasicSyntaxNode VisitBracketedArgumentList(CSSyntax.BracketedArgumentListSyntax node)
    {
        return SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(node.Arguments.Select(a => (ArgumentSyntax)a.Accept(TriviaConvertingVisitor))));
    }

    public override VisualBasicSyntaxNode VisitArgument(CSSyntax.ArgumentSyntax node)
    {
        NameColonEqualsSyntax name = null;
        if (node.NameColon != null) {
            name = SyntaxFactory.NameColonEquals((IdentifierNameSyntax)node.NameColon.Name.Accept(TriviaConvertingVisitor));
        }
        var value = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        return SyntaxFactory.SimpleArgument(name, value);
    }

    public override VisualBasicSyntaxNode VisitThrowExpression(CSSyntax.ThrowExpressionSyntax node)
    {
        var convertedExceptionExpression = (ExpressionSyntax)node.Expression.Accept(TriviaConvertingVisitor);
        if (IsReturnValueDiscarded(node)) return SyntaxFactory.ThrowStatement(convertedExceptionExpression);
        _cSharpHelperMethodDefinition.AddThrowMethod(GetStructOrClassSymbol(node));
        var convertedType = _semanticModel.GetTypeInfo(node.Parent).ConvertedType ?? _compilation.GetTypeByMetadataName("System.Object");
        var typeName = _commonConversions.GetFullyQualifiedNameSyntax(convertedType);
        var throwEx = SyntaxFactory.GenericName(CSharpHelperMethodDefinition.QualifiedThrowMethodName, SyntaxFactory.TypeArgumentList(typeName));
        var argList = ExpressionSyntaxExtensions.CreateArgList(convertedExceptionExpression);
        return SyntaxFactory.InvocationExpression(throwEx, argList);
    }

    public override VisualBasicSyntaxNode VisitCasePatternSwitchLabel(CSSyntax.CasePatternSwitchLabelSyntax node)
    {
        if (node.Pattern is CSSyntax.RelationalPatternSyntax relational) {
            var value = (ExpressionSyntax)relational.Expression.Accept(TriviaConvertingVisitor);
            var (caseClauseKind, tokenKind) = GetRelationalCaseClauseKinds(CS.CSharpExtensions.Kind(relational.OperatorToken));
            return SyntaxFactory.RelationalCaseClause(caseClauseKind,
                SyntaxFactory.Token(tokenKind), value);
        }
        var condition = node.WhenClause.Condition.SkipIntoParens();
        switch (condition) {
            case CSSyntax.BinaryExpressionSyntax bes when node.Pattern.ToString().StartsWith("var", StringComparison.InvariantCulture): //VarPatternSyntax (not available in current library version)
                var basicSyntaxNode = (ExpressionSyntax)bes.Right.Accept(TriviaConvertingVisitor);
                SyntaxKind expressionKind = bes.Kind().ConvertToken();
                return SyntaxFactory.RelationalCaseClause(GetCaseClauseFromOperatorKind(expressionKind),
                    SyntaxFactory.Token(expressionKind.GetExpressionOperatorTokenKind()), basicSyntaxNode);
            default:
                throw new NotSupportedException(condition.GetType() + " in switch case");
        }
    }

    internal static (SyntaxKind CaseClauseKind, SyntaxKind TokenKind) GetRelationalCaseClauseKinds(CS.SyntaxKind csTokenKind) => csTokenKind switch {
        CS.SyntaxKind.LessThanToken => (SyntaxKind.CaseLessThanClause, SyntaxKind.LessThanToken),
        CS.SyntaxKind.LessThanEqualsToken => (SyntaxKind.CaseLessThanOrEqualClause, SyntaxKind.LessThanEqualsToken),
        CS.SyntaxKind.GreaterThanToken => (SyntaxKind.CaseGreaterThanClause, SyntaxKind.GreaterThanToken),
        CS.SyntaxKind.GreaterThanEqualsToken => (SyntaxKind.CaseGreaterThanOrEqualClause, SyntaxKind.GreaterThanEqualsToken),
        _ => throw new NotSupportedException($"Relational operator token {csTokenKind} not supported in VB case clause")
    };

    private INamedTypeSymbol GetStructOrClassSymbol(CS.CSharpSyntaxNode node) {
        return (INamedTypeSymbol)_semanticModel.GetDeclaredSymbol(node.Ancestors().First(x => x is CSSyntax.ClassDeclarationSyntax || x is CSSyntax.StructDeclarationSyntax));
    }
    private static SyntaxKind GetCaseClauseFromOperatorKind(SyntaxKind syntaxKind)
    {
        switch (syntaxKind) {
            case SyntaxKind.EqualsExpression:
                return SyntaxKind.CaseEqualsClause;
            case SyntaxKind.NotEqualsExpression:
                return SyntaxKind.CaseNotEqualsClause;
            case SyntaxKind.LessThanOrEqualExpression:
                return SyntaxKind.CaseLessThanOrEqualClause;
            case SyntaxKind.LessThanExpression:
                return SyntaxKind.CaseLessThanClause;
            case SyntaxKind.GreaterThanOrEqualExpression:
                return SyntaxKind.CaseGreaterThanOrEqualClause;
            case SyntaxKind.GreaterThanExpression:
                return SyntaxKind.CaseGreaterThanClause;
        }
        throw new NotImplementedException(syntaxKind + " in case clause");
    }


    public override VisualBasicSyntaxNode VisitCaseSwitchLabel(CSSyntax.CaseSwitchLabelSyntax node)
    {
        return SyntaxFactory.SimpleCaseClause((ExpressionSyntax)node.Value.Accept(TriviaConvertingVisitor));
    }

    #endregion

    #region Types / Modifiers

    /// <remarks>
    /// C# needs nested array types to put a nullable annotation between ranks, e.g. "string[]?[]" is an array of "string[]?".
    /// With the annotation dropped, VB writes one array type: the outer ranks, then those of the element.
    /// </remarks>
    public override VisualBasicSyntaxNode VisitArrayType(CSSyntax.ArrayTypeSyntax node)
    {
        var elementType = (TypeSyntax)node.ElementType.Accept(TriviaConvertingVisitor);
        var ranks = node.RankSpecifiers.Select(rs => (ArrayRankSpecifierSyntax)rs.Accept(TriviaConvertingVisitor));
        return elementType is VBSyntax.ArrayTypeSyntax elementArray
            ? elementArray.WithRankSpecifiers(SyntaxFactory.List(ranks.Concat(elementArray.RankSpecifiers)))
            : SyntaxFactory.ArrayType(elementType, SyntaxFactory.List(ranks));
    }

    public override VisualBasicSyntaxNode VisitArrayRankSpecifier(CSSyntax.ArrayRankSpecifierSyntax node)
    {
        return SyntaxFactory.ArrayRankSpecifier(
            SyntaxFactory.Token(SyntaxKind.OpenParenToken),
            SyntaxFactory.TokenList(Enumerable.Repeat(SyntaxFactory.Token(SyntaxKind.CommaToken), node.Rank - 1)),
            SyntaxFactory.Token(SyntaxKind.CloseParenToken));
    }

    public override VisualBasicSyntaxNode VisitTypeParameterList(CSSyntax.TypeParameterListSyntax node)
    {
        return SyntaxFactory.TypeParameterList(node.Parameters.Select(p => (TypeParameterSyntax)p.Accept(TriviaConvertingVisitor)).ToArray());
    }

    public override VisualBasicSyntaxNode VisitTypeParameter(CSSyntax.TypeParameterSyntax node)
    {
        SyntaxToken variance = default(SyntaxToken);
        if (!node.VarianceKeyword.IsKind(CS.SyntaxKind.None)) {
            variance = SyntaxFactory.Token(node.VarianceKeyword.IsKind(CS.SyntaxKind.InKeyword) ? SyntaxKind.InKeyword : SyntaxKind.OutKeyword);
        }
        var id = _commonConversions.ConvertIdentifier(node.Identifier);
        if (_semanticModel.GetDeclaredSymbol(node) is ITypeParameterSymbol { DeclaringMethod: { } method } typeParameter && InheritsConstraints(method)) {
            return SyntaxFactory.TypeParameter(variance, id, InheritedConstraintClauseOrNull(typeParameter));
        }
        // copy generic constraints
        var clause = FindClauseForParameter(node);
        if (clause != null && !GetConstraintsWithVbEquivalent(clause).Any()) clause = null;
        return SyntaxFactory.TypeParameter(variance, id, (TypeParameterConstraintClauseSyntax)clause?.Accept(TriviaConvertingVisitor));
    }

    private static bool InheritsConstraints(IMethodSymbol method) => method.OverriddenMethod != null || method.ExplicitInterfaceImplementations.Any();

    /// <remarks>
    /// A C# override or explicit interface implementation inherits the constraints of the method's type parameters and may only repeat
    /// class or struct (CS0460), but VB requires them repeated: without them the method overrides or implements nothing (BC32077, BC32078).
    /// The type parameter symbol has the inherited constraints, with the method's own type parameters substituted.
    /// https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/generic-type-parameters-errors#constraints-on-overrides-and-explicit-implementations
    /// </remarks>
    private TypeParameterConstraintClauseSyntax InheritedConstraintClauseOrNull(ITypeParameterSymbol typeParameter)
    {
        var constraints = new List<ConstraintSyntax>();
        if (typeParameter.HasReferenceTypeConstraint) constraints.Add(ClassConstraint());
        if (typeParameter.HasValueTypeConstraint) constraints.Add(StructureConstraint());
        constraints.AddRange(typeParameter.ConstraintTypes.Select(t => SyntaxFactory.TypeConstraint((TypeSyntax)_commonConversions.VbSyntaxGenerator.TypeExpression(t))));
        if (typeParameter.HasConstructorConstraint) constraints.Add(NewConstraint());
        return ConstraintClauseOrNull(constraints);
    }

    private static TypeParameterConstraintClauseSyntax ConstraintClauseOrNull(IReadOnlyList<ConstraintSyntax> constraints) => constraints.Count switch {
        0 => null,
        1 => SyntaxFactory.TypeParameterSingleConstraintClause(constraints[0]),
        _ => SyntaxFactory.TypeParameterMultipleConstraintClause(SyntaxFactory.SeparatedList(constraints))
    };

    private static ConstraintSyntax ClassConstraint() => SyntaxFactory.ClassConstraint(SyntaxFactory.Token(SyntaxKind.ClassKeyword));
    private static ConstraintSyntax StructureConstraint() => SyntaxFactory.StructureConstraint(SyntaxFactory.Token(SyntaxKind.StructureKeyword));
    private static ConstraintSyntax NewConstraint() => SyntaxFactory.NewConstraint(SyntaxFactory.Token(SyntaxKind.NewKeyword));

    public override VisualBasicSyntaxNode VisitTypeParameterConstraintClause(CSSyntax.TypeParameterConstraintClauseSyntax node)
    {
        return ConstraintClauseOrNull(GetConstraintsWithVbEquivalent(node).Select(c => (ConstraintSyntax)c.Accept(TriviaConvertingVisitor)).ToArray());
    }

    /// <remarks>
    /// C#'s notnull and default constraints only inform nullable analysis: neither is a constraint in metadata, and VB has no equivalent.
    /// notnull is a contextual keyword, so it is a type constraint wherever a type of that name is in scope.
    /// https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/where-generic-type-constraint
    /// </remarks>
    private IEnumerable<CSSyntax.TypeParameterConstraintSyntax> GetConstraintsWithVbEquivalent(CSSyntax.TypeParameterConstraintClauseSyntax clause)
    {
        var hasNotNullConstraint = _semanticModel.GetSymbolInfo(clause.Name).Symbol is ITypeParameterSymbol { HasNotNullConstraint: true };
        return clause.Constraints.Where(c => c switch {
            CSSyntax.DefaultConstraintSyntax => false,
            CSSyntax.TypeConstraintSyntax { Type: CSSyntax.IdentifierNameSyntax { Identifier.ValueText: "notnull" } } => !hasNotNullConstraint,
            _ => true
        });
    }

    public override VisualBasicSyntaxNode VisitClassOrStructConstraint(CSSyntax.ClassOrStructConstraintSyntax node)
    {
        if (node.IsKind(CS.SyntaxKind.ClassConstraint))
            return ClassConstraint();
        if (node.IsKind(CS.SyntaxKind.StructConstraint))
            return StructureConstraint();
        throw new NotSupportedException();
    }

    public override VisualBasicSyntaxNode VisitTypeConstraint(CSSyntax.TypeConstraintSyntax node)
    {
        return SyntaxFactory.TypeConstraint((TypeSyntax)node.Type.Accept(TriviaConvertingVisitor));
    }

    public override VisualBasicSyntaxNode VisitConstructorConstraint(CSSyntax.ConstructorConstraintSyntax node)
    {
        return NewConstraint();
    }

    private static CSSyntax.TypeParameterConstraintClauseSyntax FindClauseForParameter(CSSyntax.TypeParameterSyntax node)
    {
        SyntaxList<CSSyntax.TypeParameterConstraintClauseSyntax> clauses;
        var parentBlock = node.Parent.Parent;
        clauses = parentBlock.TypeSwitch(
            (CSSyntax.MethodDeclarationSyntax m) => m.ConstraintClauses,
            (CSSyntax.ClassDeclarationSyntax c) => c.ConstraintClauses,
            (CSSyntax.DelegateDeclarationSyntax d) => d.ConstraintClauses,
            (CSSyntax.InterfaceDeclarationSyntax i) => i.ConstraintClauses,
            _ => { throw new NotImplementedException($"{_.GetType().FullName} not implemented!"); }
        );
        return clauses.FirstOrDefault(c => c.Name.ToString() == node.ToString());
    }

    public override VisualBasicSyntaxNode VisitPredefinedType(CSSyntax.PredefinedTypeSyntax node)
    {
        return SyntaxFactory.PredefinedType(SyntaxFactory.Token(CS.CSharpExtensions.Kind(node.Keyword).ConvertToken()));
    }

    /// <remarks>
    /// For a reference type or an unconstrained type parameter, C#'s ? is a nullable annotation, not System.Nullable(Of T).
    /// VB has no such annotation and only allows ? on a value type (BC33101), so the annotation is dropped.
    /// https://learn.microsoft.com/en-us/dotnet/csharp/nullable-references
    /// </remarks>
    public override VisualBasicSyntaxNode VisitNullableType(CSSyntax.NullableTypeSyntax node)
    {
        var elementType = (TypeSyntax)node.ElementType.Accept(TriviaConvertingVisitor);
        return _semanticModel.GetTypeInfo(node).Type is { TypeKind: not TypeKind.Error } type && !type.IsNullable()
            ? elementType
            : SyntaxFactory.NullableType(elementType);
    }

    public override VisualBasicSyntaxNode VisitOmittedTypeArgument(CSSyntax.OmittedTypeArgumentSyntax node)
    {
        return SyntaxFactory.ParseTypeName("");
    }

    #endregion

    #region NameSyntax

    public override VisualBasicSyntaxNode VisitIdentifierName(CSSyntax.IdentifierNameSyntax node)
    {
        if (_semanticModel.GetNativeIntegerTypeOrNull(node) is { } nativeIntegerType) {
            return _commonConversions.GetFullyQualifiedNameSyntax(nativeIntegerType, allowGlobalPrefix: false);
        }
        if (node.Parent is CSSyntax.MemberAccessExpressionSyntax or CSSyntax.MemberBindingExpressionSyntax
            && _semanticModel.GetSymbolInfo(node).Symbol is IFieldSymbol field && VbTupleElementNames.ItemNameIfInvalid(field) is { } itemName
            && _semanticModel.GetAncestorOperationOrNull<INameOfOperation>(node) == null) {
            return SyntaxFactory.IdentifierName(itemName);
        }
        return WrapTypedNameIfNecessary(SyntaxFactory.IdentifierName(_commonConversions.ConvertIdentifier(node.Identifier)), node);
    }

    public override VisualBasicSyntaxNode VisitGenericName(CSSyntax.GenericNameSyntax node)
    {
        return WrapTypedNameIfNecessary(SyntaxFactory.GenericName(_commonConversions.ConvertIdentifier(node.Identifier), (TypeArgumentListSyntax)node.TypeArgumentList.Accept(TriviaConvertingVisitor)), node);
    }

    public override VisualBasicSyntaxNode VisitQualifiedName(CSSyntax.QualifiedNameSyntax node)
    {
        return WrapTypedNameIfNecessary(SyntaxFactory.QualifiedName((NameSyntax)node.Left.Accept(TriviaConvertingVisitor), (SimpleNameSyntax)node.Right.Accept(TriviaConvertingVisitor)), node);
    }

    public override VisualBasicSyntaxNode VisitAliasQualifiedName(CSSyntax.AliasQualifiedNameSyntax node)
    {
        return WrapTypedNameIfNecessary(SyntaxFactory.QualifiedName((NameSyntax)node.Alias.Accept(TriviaConvertingVisitor), (SimpleNameSyntax)node.Name.Accept(TriviaConvertingVisitor)), node);
    }

    public override VisualBasicSyntaxNode VisitTypeArgumentList(CSSyntax.TypeArgumentListSyntax node)
    {
        return SyntaxFactory.TypeArgumentList(SyntaxFactory.SeparatedList(node.Arguments.Select(a => (TypeSyntax)a.Accept(TriviaConvertingVisitor))));
    }

    private VisualBasicSyntaxNode WrapTypedNameIfNecessary(ExpressionSyntax name, CSSyntax.ExpressionSyntax originalName)
    {
        if (originalName.Parent is CSSyntax.NameSyntax
            || originalName.Parent is CSSyntax.AttributeSyntax
            || originalName.Parent is CSSyntax.MemberAccessExpressionSyntax
            || originalName.Parent is CSSyntax.MemberBindingExpressionSyntax
            || originalName.Parent is CSSyntax.InvocationExpressionSyntax
            || _semanticModel.SyntaxTree != originalName.SyntaxTree)
            return name;

        var symbolInfo = _semanticModel.GetSymbolInfo(originalName);
        var symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
        if (symbol.IsKind(SymbolKind.Method)) {
            var addressOf = SyntaxFactory.AddressOfExpression(name);

            var formalParameterTypeOrNull = GetOverloadedFormalParameterTypeOrNull(originalName);
            if (formalParameterTypeOrNull != null) {
                return SyntaxFactory.ObjectCreationExpression(formalParameterTypeOrNull)
                    .WithArgumentList(ExpressionSyntaxExtensions.CreateArgList(addressOf));
            }

            return addressOf;
        }

        return name;
    }

    private TypeSyntax GetOverloadedFormalParameterTypeOrNull(CSSyntax.ExpressionSyntax argumentChildExpression)
    {
        if (argumentChildExpression?.Parent is CSSyntax.ArgumentSyntax nameArgument &&
            nameArgument.Parent?.Parent is CSSyntax.InvocationExpressionSyntax ies) {
            var argIndex = ies.ArgumentList.Arguments.IndexOf(nameArgument);
            //TODO: Deal with named parameters
            var symbolInfo = _semanticModel.GetSymbolInfo(ies.Expression);
            var destinationType = symbolInfo.ExtractBestMatch<ISymbol>(m => m.GetParameters().Length > argIndex);
            if (destinationType != null) {
                var symbolType = destinationType.GetParameters()[argIndex].Type;
                return _commonConversions.GetFullyQualifiedNameSyntax(symbolType);
            }
        }

        return null;
    }

    #endregion
}