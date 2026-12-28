using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;

namespace ICSharpCode.CodeConverter.CSharp;

/// <summary>
/// As of VS2019 Preview 3, Roslyn's SyntaxFactory no longer aims to provide a valid syntax tree in the default case.
/// Not passing some elements no longer always means "use the thing that works in most cases", but "don't use one at all" for some special cases.
/// I'll add those special methods here as they come up alongside other helper methods.
/// </summary>
public static class ValidSyntaxFactory
{
    public static readonly TypeSyntax VarType = SyntaxFactory.ParseTypeName("var");

    /// <summary>
    /// As of VS2019 Preview 3 this is required since not passing these arguments now means "I don't want any parentheses"
    /// https://github.com/dotnet/roslyn/issues/33685
    /// https://github.com/icsharpcode/CodeConverter/issues/246
    /// </summary>
    public static SwitchStatementSyntax SwitchStatement(ExpressionSyntax expr, List<SwitchSectionSyntax> sections)
    {
        return SyntaxFactory.SwitchStatement(SyntaxFactory.Token(SyntaxKind.SwitchKeyword),
            SyntaxFactory.Token(SyntaxKind.OpenParenToken), expr,
            SyntaxFactory.Token(SyntaxKind.CloseParenToken), SyntaxFactory.Token(SyntaxKind.OpenBraceToken),
            SyntaxFactory.List(sections), SyntaxFactory.Token(SyntaxKind.CloseBraceToken));
    }

    /// <summary>As of VS 17.7.0 Preview 2.0, the equivalent overload on SyntaxFactory is broken</summary>
    public static UsingDirectiveSyntax UsingDirective(SyntaxToken staticKeyword, NameEqualsSyntax alias, NameSyntax name)
        => SyntaxFactory.UsingDirective(globalKeyword: default, usingKeyword: SyntaxFactory.Token(SyntaxKind.UsingKeyword), staticKeyword, alias, name, semicolonToken: SyntaxFactory.Token(SyntaxKind.SemicolonToken));

    public static ExpressionSyntax MemberAccess(params string[] nameParts) => MemberAccess(null, nameParts);

    public static ExpressionSyntax MemberAccess(ExpressionSyntax lhs, params string[] nameParts)
    {
        foreach (var namePart in nameParts) {
            if (lhs == null) lhs = ValidSyntaxFactory.IdentifierName(namePart);
            else {
                lhs = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    lhs, ValidSyntaxFactory.IdentifierName(namePart));
            }
        }

        return lhs;
    }

    public static CastExpressionSyntax CastExpression(TypeSyntax type, ExpressionSyntax expressionSyntax)
    {
        expressionSyntax = ParenthesizeExpressionForCast(expressionSyntax);
        return SyntaxFactory.CastExpression(type, expressionSyntax);
    }

    /// <summary>
    /// There are a bunch more cases, but we should let the simplifier annotation do its job
    /// https://docs.microsoft.com/en-us/dotnet/csharp/language-reference/operators/
    /// </summary>
    private static ExpressionSyntax ParenthesizeExpressionForCast(ExpressionSyntax expressionSyntax)
    {
        bool boundExpression = expressionSyntax is MemberAccessExpressionSyntax ||
                               expressionSyntax is ConditionalAccessExpressionSyntax ||
                               expressionSyntax is ElementAccessExpressionSyntax ||
                               expressionSyntax is InvocationExpressionSyntax ||
                               expressionSyntax is ParenthesizedExpressionSyntax ||
                               expressionSyntax is LambdaExpressionSyntax ||
                               expressionSyntax is LiteralExpressionSyntax ||
                               expressionSyntax is IdentifierNameSyntax ||
                               expressionSyntax is ObjectCreationExpressionSyntax;
        if (!boundExpression) {
            expressionSyntax = SyntaxFactory.ParenthesizedExpression(expressionSyntax).WithAdditionalAnnotations(Simplifier.Annotation);
        }

        return expressionSyntax;
    }

    public static MethodDeclarationSyntax CreateParameterlessMethod(string newMethodName, TypeSyntax type, BlockSyntax body)
    {
        var parameterList = SyntaxFactory.ParameterList();
        return CreateMethod(newMethodName, type, parameterList, body);
    }

    public static MethodDeclarationSyntax CreateMethod(string newMethodName, TypeSyntax type, ParameterListSyntax parameterList, BlockSyntax body, bool isStatic = true)
    {
        var modifiers = isStatic ? SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.StaticKeyword)) : SyntaxFactory.TokenList();
        var typeConstraints = SyntaxFactory.List<TypeParameterConstraintClauseSyntax>();

        var methodAttrs = SyntaxFactory.List<AttributeListSyntax>();

        ArrowExpressionClauseSyntax arrowExpression = null;
        if (body.Statements.TryUnpackSingleStatement(out var singleStatement) && singleStatement.TryUnpackSingleExpressionFromStatement(out var expression)) {
            body = null;
            arrowExpression = SyntaxFactory.ArrowExpressionClause(expression);
        }
        var methodDecl = SyntaxFactory.MethodDeclaration(methodAttrs, modifiers, type, null,
            SyntaxFactory.Identifier(newMethodName), null, parameterList, typeConstraints, body, arrowExpression);

        if (arrowExpression != null) methodDecl = methodDecl.WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken));
        return methodDecl;
    }


    /// <remarks>
    /// CodeAnalysis upgrade to 3.0.0 needed for VarPattern. Correct text comes out, but tree is invalid so the tests this will generate "CS0825: The contextual keyword 'var' may only appear within a local variable declaration or in script code"
    /// </remarks>
    public static DeclarationPatternSyntax VarPattern(SyntaxToken varName) => SyntaxFactory.DeclarationPattern(VarType, SyntaxFactory.SingleVariableDesignation(varName));

    public static LiteralExpressionSyntax NullExpression => SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression);
    public static LiteralExpressionSyntax DefaultExpression => SyntaxFactory.LiteralExpression(SyntaxKind.DefaultLiteralExpression);
    public static LiteralExpressionSyntax TrueExpression => SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression);
    public static LiteralExpressionSyntax FalseExpression => SyntaxFactory.LiteralExpression(SyntaxKind.FalseLiteralExpression);

    public static IdentifierNameSyntax NameOf() => ValidSyntaxFactory.IdentifierName(
        SyntaxFactory.Identifier(SyntaxTriviaList.Empty, SyntaxKind.NameOfKeyword, "nameof", "nameof", SyntaxTriviaList.Empty)
    );

    public static ExpressionSyntax NullableHasValueExpression(this ExpressionSyntax node) => SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, node.AddParens(), ValidSyntaxFactory.IdentifierName(nameof(Nullable<int>.HasValue)));
    public static ExpressionSyntax NullableGetValueExpression(this ExpressionSyntax node) => SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, node.AddParens(), ValidSyntaxFactory.IdentifierName(nameof(Nullable<int>.Value)));

    public static IdentifierNameSyntax IdentifierName(string name) => SyntaxFactory.IdentifierName(CommonConversions.CsEscapedIdentifier(name));
    public static IdentifierNameSyntax IdentifierName(SyntaxToken identifier) =>
        SyntaxFacts.IsValidIdentifier(identifier.Text) ? SyntaxFactory.IdentifierName(identifier) : IdentifierName(identifier.Text).WithLeadingTrivia(identifier.LeadingTrivia).WithTrailingTrivia(identifier.TrailingTrivia);

    /// <summary>
    /// Names the member only when C# wouldn't infer the same name from the expression
    /// </summary>
    public static AnonymousObjectMemberDeclaratorSyntax AnonymousObjectMember(string name, ExpressionSyntax expression)
    {
        var nameEquals = GetInferredMemberName(expression) == name ? null : SyntaxFactory.NameEquals(IdentifierName(name));
        return SyntaxFactory.AnonymousObjectMemberDeclarator(nameEquals, expression);
    }

    private static string GetInferredMemberName(ExpressionSyntax expression) => expression switch {
        IdentifierNameSyntax id when !id.HasAnnotations(AnnotationConstants.ParentPropertyAccessorKindAnnotation) => id.Identifier.ValueText, // Otherwise it's renamed later
        MemberAccessExpressionSyntax { Name: var name } => name.Identifier.ValueText,
        _ => null
    };
}
