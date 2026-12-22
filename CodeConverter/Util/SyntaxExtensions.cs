namespace ICSharpCode.CodeConverter.Util;

internal static class SyntaxExtensions
{
    public static CS.Syntax.ExpressionSyntax SkipIntoParens(this CS.Syntax.ExpressionSyntax expression)
    {
        if (expression == null)
            return null;
        while (expression is CS.Syntax.ParenthesizedExpressionSyntax pes) {
            expression = pes.Expression;
        }
        return expression;
    }
    public static bool AnyInParens(this CS.Syntax.ExpressionSyntax expression, Func<CS.Syntax.ExpressionSyntax, bool> predicate)
    {
        if (expression == null) return false;
        while (true) {
            if (predicate(expression)) return true;
            if (expression is not CS.Syntax.ParenthesizedExpressionSyntax pes) return false;
            expression = pes.Expression;
        }
    }

    public static VBSyntax.ExpressionSyntax SkipIntoParens(this VBSyntax.ExpressionSyntax expression)
    {
        if (expression == null)
            return null;
        while (expression is VBSyntax.ParenthesizedExpressionSyntax pes) {
            expression = pes.Expression;
        }
        return expression;
    }

    /// <summary>
    /// The outermost parentheses or null-forgiving operators directly around <paramref name="expression"/>, which is where it meets
    /// its syntactic context. Neither changes the value: the null-forgiving operator has no effect at run time.
    /// https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/null-forgiving
    /// </summary>
    public static CS.Syntax.ExpressionSyntax OutermostParenthesizedOrNullForgivingOrSelf(this CS.Syntax.ExpressionSyntax expression)
    {
        while (expression.Parent is CS.Syntax.ParenthesizedExpressionSyntax
               or CS.Syntax.PostfixUnaryExpressionSyntax { RawKind: (int)CS.SyntaxKind.SuppressNullableWarningExpression }) {
            expression = (CS.Syntax.ExpressionSyntax)expression.Parent;
        }
        return expression;
    }

    /// <summary>The outermost parentheses directly around <paramref name="expression"/>, which is where it meets its syntactic context</summary>
    public static VBSyntax.ExpressionSyntax OutermostParenthesizedOrSelf(this VBSyntax.ExpressionSyntax expression)
    {
        while (expression.Parent is VBSyntax.ParenthesizedExpressionSyntax parenthesized) expression = parenthesized;
        return expression;
    }

    public static CS.Syntax.ExpressionSyntax SkipOutOfParens(this CS.Syntax.ExpressionSyntax expression)
    {
        if (expression == null)
            return null;
        while (expression is CS.Syntax.ParenthesizedExpressionSyntax pes) {
            expression = pes.Parent as CS.Syntax.ExpressionSyntax;
        }
        return expression;
    }

    public static VBSyntax.ExpressionSyntax SkipOutOfParens(this VBSyntax.ExpressionSyntax expression)
    {
        if (expression == null)
            return null;
        while (expression is VBSyntax.ParenthesizedExpressionSyntax pes) {
            expression = pes.Parent as VBSyntax.ExpressionSyntax;
        }
        return expression;
    }

    public static bool IsParentKind(this SyntaxNode node, CS.SyntaxKind kind)
    {
        return node != null && node.Parent.IsKind(kind);
    }

    public static bool IsParentKind(this SyntaxNode node, VBasic.SyntaxKind kind)
    {
        return node?.Parent.IsKind(kind) == true;
    }

    public static bool IsParentKind(this SyntaxToken node, CS.SyntaxKind kind)
    {
        return node.Parent?.IsKind(kind) == true;
    }

    public static TSymbol GetEnclosingSymbol<TSymbol>(this SemanticModel semanticModel, int position, CancellationToken cancellationToken)
        where TSymbol : ISymbol
    {
        for (var symbol = semanticModel.GetEnclosingSymbol(position, cancellationToken);
             symbol != null;
             symbol = symbol.ContainingSymbol) {
            if (symbol is TSymbol) {
                return (TSymbol)symbol;
            }
        }

        return default(TSymbol);
    }
}