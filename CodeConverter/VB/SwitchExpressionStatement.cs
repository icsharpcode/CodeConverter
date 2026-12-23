using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;
using ExpressionSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.ExpressionSyntax;
using StatementSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.StatementSyntax;
using SyntaxFactory = Microsoft.CodeAnalysis.VisualBasic.SyntaxFactory;
using SyntaxKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;
using TypeSyntax = Microsoft.CodeAnalysis.VisualBasic.Syntax.TypeSyntax;

namespace ICSharpCode.CodeConverter.VB;

/// <summary>
/// VB has no switch expression. Where its value is returned, assigned or declared, it becomes a Select Case whose
/// blocks return, assign or throw each arm, for arms whose patterns a Case clause can test the same way:
/// constants on a non-nullable value type or a String, relational patterns on a non-nullable value type, "or" of those,
/// "&gt;= a and &lt;= b", and the discard. Select Case on a String compares with =, which takes Nothing and "" as equal,
/// so a String switch with a null or "" arm is not converted, nor are type, property and var patterns and when clauses.
/// A switch expression that matches no arm throws (https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/switch-expression#non-exhaustive-switch-expressions),
/// so a Select Case without Case Else gets one that throws.
/// </summary>
internal class SwitchExpressionStatement
{
    private readonly SemanticModel _semanticModel;
    private readonly CommentConvertingVisitorWrapper<VisualBasicSyntaxNode> _nodesVisitor;
    private readonly CommonConversions _commonConversions;

    public SwitchExpressionStatement(SemanticModel semanticModel, CommentConvertingVisitorWrapper<VisualBasicSyntaxNode> nodesVisitor, CommonConversions commonConversions)
    {
        _semanticModel = semanticModel;
        _nodesVisitor = nodesVisitor;
        _commonConversions = commonConversions;
    }

    public static bool IsSwitchExpression(CSSyntax.ExpressionSyntax expression, out CSSyntax.SwitchExpressionSyntax switchExpression)
    {
        switchExpression = expression?.SkipIntoParens() as CSSyntax.SwitchExpressionSyntax;
        return switchExpression != null;
    }

    /// <summary>Like the statement visitors, keeps the containing member or lambda when the switch can't be converted.</summary>
    public StatementSyntax ConvertOrErrorComment(CSSyntax.SwitchExpressionSyntax node, Func<ExpressionSyntax, StatementSyntax> useArm)
    {
        try {
            return Convert(node, useArm);
        } catch (Exception e) {
            return SyntaxFactory.EmptyStatement().WithVbTrailingErrorComment(node, e);
        }
    }

    public StatementSyntax Convert(CSSyntax.SwitchExpressionSyntax node, Func<ExpressionSyntax, StatementSyntax> useArm)
    {
        var governingType = _semanticModel.GetTypeInfo(node.GoverningExpression).Type;
        var armsConvertToSwitchType = !CS.CSharpExtensions.GetConversion(_semanticModel, node).IsSwitchExpression;
        var switchType = armsConvertToSwitchType ? _semanticModel.GetTypeInfo(node) : default;
        var blocks = node.Arms.Select(arm => ConvertArm(arm, governingType, switchType, useArm)).ToList();
        if (!node.Arms.Any(arm => arm.Pattern is CSSyntax.DiscardPatternSyntax)) {
            blocks.Add(SyntaxFactory.CaseElseBlock(SyntaxFactory.CaseElseStatement(SyntaxFactory.ElseCaseClause()),
                SyntaxFactory.SingletonList<StatementSyntax>(SyntaxFactory.ThrowStatement(NoArmMatchedException()))));
        }
        return SyntaxFactory.SelectBlock(
            SyntaxFactory.SelectStatement((ExpressionSyntax)node.GoverningExpression.Accept(_nodesVisitor)).WithCaseKeyword(SyntaxFactory.Token(SyntaxKind.CaseKeyword))
                .WithCsSourceMappingFrom(node.OpenBraceToken),
            SyntaxFactory.List(blocks),
            SyntaxFactory.EndSelectStatement().WithCsSourceMappingFrom(node.CloseBraceToken));
    }

    private CaseBlockSyntax ConvertArm(CSSyntax.SwitchExpressionArmSyntax arm, ITypeSymbol governingType, TypeInfo switchType, Func<ExpressionSyntax, StatementSyntax> useArm)
    {
        if (arm.WhenClause != null) {
            throw new NotSupportedException("A switch expression arm with a when clause is not supported");
        }
        var statement = arm.Expression is CSSyntax.ThrowExpressionSyntax throwExpression
            ? SyntaxFactory.ThrowStatement((ExpressionSyntax)throwExpression.Expression.Accept(_nodesVisitor))
            : useArm(ConvertArmValue(arm.Expression, switchType));
        var statements = SyntaxFactory.SingletonList(statement.WithCsSourceMappingFrom(arm));
        if (arm.Pattern is CSSyntax.DiscardPatternSyntax) {
            return SyntaxFactory.CaseElseBlock(SyntaxFactory.CaseElseStatement(SyntaxFactory.ElseCaseClause()).WithCsSourceMappingFrom(arm.Pattern), statements);
        }
        return SyntaxFactory.CaseBlock(SyntaxFactory.CaseStatement(SyntaxFactory.SeparatedList(ConvertPattern(arm.Pattern, governingType))).WithCsSourceMappingFrom(arm.Pattern), statements);
    }

    /// <remarks>
    /// Unless C# converts each arm straight to the target (a switch expression conversion), each arm converts to the type of
    /// the switch first, so where the switch's value converts further (boxed to Object, say), an arm of another type has to be
    /// converted the same way: "true => 1, _ => 2.5" gives 1.0, not 1.
    /// </remarks>
    private ExpressionSyntax ConvertArmValue(CSSyntax.ExpressionSyntax armExpression, TypeInfo switchTypeInfo)
    {
        var value = (ExpressionSyntax)armExpression.Accept(_nodesVisitor);
        var armType = _semanticModel.GetTypeInfo(armExpression).Type;
        if (switchTypeInfo.Type == null || armType == null || SymbolEqualityComparer.Default.Equals(armType, switchTypeInfo.Type)
            || SymbolEqualityComparer.Default.Equals(switchTypeInfo.ConvertedType, switchTypeInfo.Type)) {
            return value;
        }
        return SyntaxFactory.CTypeExpression(value, (TypeSyntax)_commonConversions.VbSyntaxGenerator.TypeExpression(switchTypeInfo.Type));
    }

    private IEnumerable<CaseClauseSyntax> ConvertPattern(CSSyntax.PatternSyntax pattern, ITypeSymbol governingType)
    {
        switch (pattern) {
            case CSSyntax.ParenthesizedPatternSyntax parenthesized:
                return ConvertPattern(parenthesized.Pattern, governingType);
            case CSSyntax.BinaryPatternSyntax { RawKind: (int)CS.SyntaxKind.OrPattern } either:
                return ConvertPattern(either.Left, governingType).Concat(ConvertPattern(either.Right, governingType));
            case CSSyntax.BinaryPatternSyntax { RawKind: (int)CS.SyntaxKind.AndPattern } both when IsComparableValueType(governingType)
                                                                                              && TryGetRange(both, out var low, out var high):
                return new[] { SyntaxFactory.RangeCaseClause(Convert(low), Convert(high)) };
            case CSSyntax.RelationalPatternSyntax relational when IsComparableValueType(governingType):
                var (clauseKind, tokenKind) = NodesVisitor.GetRelationalCaseClauseKinds(CS.CSharpExtensions.Kind(relational.OperatorToken));
                return new[] { SyntaxFactory.RelationalCaseClause(clauseKind, SyntaxFactory.Token(tokenKind), Convert(relational.Expression)) };
            case CSSyntax.ConstantPatternSyntax constant when CanCompareWithEquals(constant, governingType):
                return new[] { SyntaxFactory.SimpleCaseClause(Convert(constant.Expression)) };
            default:
                throw new NotSupportedException($"A switch expression arm with the pattern '{pattern}' is not supported");
        }
    }

    private bool CanCompareWithEquals(CSSyntax.ConstantPatternSyntax constant, ITypeSymbol governingType)
    {
        if (_semanticModel.GetSymbolInfo(constant.Expression).Symbol is ITypeSymbol) return false;
        var value = _semanticModel.GetConstantValue(constant.Expression);
        if (!value.HasValue || value.Value is double.NaN or float.NaN) return false;
        if (governingType?.SpecialType == SpecialType.System_String) return value.Value is string { Length: > 0 };
        return IsComparableValueType(governingType) && value.Value != null;
    }

    private static bool IsComparableValueType(ITypeSymbol type) =>
        type is { IsValueType: true, TypeKind: not TypeKind.TypeParameter } && !type.IsNullable();

    private static bool TryGetRange(CSSyntax.BinaryPatternSyntax and, out CSSyntax.ExpressionSyntax low, out CSSyntax.ExpressionSyntax high)
    {
        low = BoundOf(and.Left, CS.SyntaxKind.GreaterThanEqualsToken) ?? BoundOf(and.Right, CS.SyntaxKind.GreaterThanEqualsToken);
        high = BoundOf(and.Left, CS.SyntaxKind.LessThanEqualsToken) ?? BoundOf(and.Right, CS.SyntaxKind.LessThanEqualsToken);
        return low != null && high != null;
    }

    private static CSSyntax.ExpressionSyntax BoundOf(CSSyntax.PatternSyntax pattern, CS.SyntaxKind operatorKind) =>
        pattern is CSSyntax.RelationalPatternSyntax relational && relational.OperatorToken.IsKind(operatorKind) ? relational.Expression : null;

    private ExpressionSyntax Convert(CSSyntax.ExpressionSyntax expression) => (ExpressionSyntax)expression.Accept(_nodesVisitor);

    private ExpressionSyntax NoArmMatchedException()
    {
        var exceptionType = _semanticModel.Compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.SwitchExpressionException")
            ?? _semanticModel.Compilation.GetTypeByMetadataName("System.InvalidOperationException");
        return SyntaxFactory.ObjectCreationExpression(SyntaxFactory.List<AttributeListSyntax>(),
            _commonConversions.GetFullyQualifiedNameSyntax(exceptionType), SyntaxFactory.ArgumentList(), null);
    }
}
