using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ICSharpCode.CodeConverter.CSharp;
#nullable enable

/// <summary>
/// Use as `KnownNullability?` where null means nullability is not known, the expression may or may not be null
/// </summary>
public enum KnownNullability : byte
{
    Null,
    NotNull
}

internal class VisualBasicNullableExpressionsConverter
{
    public IQueryTracker? QueryTracker { get; set; }
    public bool IsWithinExpressionTree => QueryTracker?.IsWithinExpressionTree == true;
    private readonly SemanticModel _semanticModel;
    private static readonly IsPatternExpressionSyntax NotFormattedIsPattern = ((IsPatternExpressionSyntax)SyntaxFactory.ParseExpression("is {}"));
    private static readonly IsPatternExpressionSyntax NotFormattedNegatedIsPattern = ((IsPatternExpressionSyntax)SyntaxFactory.ParseExpression("is not {}"));

    private static readonly NullableTypeSyntax NullableBoolType = SyntaxFactory.NullableType(SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.BoolKeyword)));
    private static readonly ExpressionSyntax Null = ValidSyntaxFactory.CastExpression(NullableBoolType, ValidSyntaxFactory.NullExpression);
    private static readonly ExpressionSyntax False = ValidSyntaxFactory.CastExpression(NullableBoolType, ValidSyntaxFactory.FalseExpression);
    private static readonly ExpressionSyntax True = ValidSyntaxFactory.CastExpression(NullableBoolType, ValidSyntaxFactory.TrueExpression);

    private int _argCounter;
    /// <summary>
    /// The code with this annotation is not nullable (even though the source code that created it is)
    /// </summary>
    private static readonly SyntaxAnnotation IsNotNullableAnnotation = new("CodeConverter.Nullable", false.ToString());

    /// <summary>
    /// Marks a comparison already negated for its parent Not. By the time Not is visited, its operand has already been expanded to the HasValue form,
    /// so the comparison negates itself while it can still use the lifted operator, and Not skips its own negation.
    /// </summary>
    public static readonly SyntaxAnnotation NegatedForParentNotAnnotation = new("CodeConverter.NegatedForParentNot");

    public VisualBasicNullableExpressionsConverter(SemanticModel semanticModel) => _semanticModel = semanticModel;

    public ExpressionSyntax InvokeConversionWhenNotNull(VBSyntax.ExpressionSyntax vbExpr, ExpressionSyntax csExpr, MemberAccessExpressionSyntax conversionMethod, TypeSyntax castType)
    {
        var hasValueCheck = HasValue(vbExpr, ref csExpr);
        var arguments = SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(csExpr)));
        ExpressionSyntax invocation = SyntaxFactory.InvocationExpression(conversionMethod, arguments);
        invocation = ValidSyntaxFactory.CastExpression(castType, invocation);

        return hasValueCheck.Conditional(invocation, ValidSyntaxFactory.NullExpression).AddParens();
    }

    public ExpressionSyntax WithBinaryExpressionLogicForNullableTypes(VBSyntax.BinaryExpressionSyntax vbNode, TypeInfo lhsTypeInfo, TypeInfo rhsTypeInfo, BinaryExpressionSyntax csBinExp, ExpressionSyntax lhs, ExpressionSyntax rhs)
    {
        if (IsWithinExpressionTree) return ForExpressionTree(vbNode, lhsTypeInfo, rhsTypeInfo, csBinExp, lhs, rhs);
        if (!IsSupported(vbNode.Kind()) || 
            !lhsTypeInfo.ConvertedType.IsNullable() ||
            !rhsTypeInfo.ConvertedType.IsNullable()) {
            return csBinExp;
        }
        var isLhsNullable = IsNullable(vbNode.Left, lhs, lhsTypeInfo);
        var isRhsNullable = IsNullable(vbNode.Right, rhs, rhsTypeInfo);
        if (!isLhsNullable && !isRhsNullable) return csBinExp.WithAdditionalAnnotations(IsNotNullableAnnotation);

        return WithBinaryExpressionLogicForNullableTypes(vbNode, csBinExp, lhs, rhs, isLhsNullable, isRhsNullable);
    }

    /// <summary>
    /// Providers translate plain C# operators, but C# only allows a bool? operand of &amp;&amp; or || as `x == true`, which is right where VB treats Nothing as False
    /// </summary>
    private ExpressionSyntax ForExpressionTree(VBSyntax.BinaryExpressionSyntax vbNode, TypeInfo lhsTypeInfo, TypeInfo rhsTypeInfo, BinaryExpressionSyntax csBinExp, ExpressionSyntax lhs, ExpressionSyntax rhs)
    {
        if (IsSupported(vbNode.Kind()) && !vbNode.IsKind(VBasic.SyntaxKind.AndAlsoExpression, VBasic.SyntaxKind.OrElseExpression)) {
            return csBinExp.WithAdditionalAnnotations(IsNotNullableAnnotation, CSharpUtil.MayCompareNullAnnotation); // C#'s lifted comparisons are bool
        }
        if (!vbNode.IsKind(VBasic.SyntaxKind.AndAlsoExpression, VBasic.SyntaxKind.OrElseExpression) || !vbNode.IsOnlyTestedForTrue(_semanticModel)) return csBinExp;
        var isLhsNullable = IsNullable(vbNode.Left, lhs, lhsTypeInfo);
        var isRhsNullable = IsNullable(vbNode.Right, rhs, rhsTypeInfo);
        if (isLhsNullable) lhs = lhs.AddParens().EqualsTrue();
        if (isRhsNullable) rhs = rhs.AddParens().EqualsTrue();
        return csBinExp.WithLeft(lhs).WithRight(rhs).WithAdditionalAnnotations(IsNotNullableAnnotation);
    }

    private ExpressionSyntax WithBinaryExpressionLogicForNullableTypes(Microsoft.CodeAnalysis.VisualBasic.Syntax.BinaryExpressionSyntax vbNode, BinaryExpressionSyntax csBinExp, ExpressionSyntax lhs, ExpressionSyntax rhs, bool isLhsNullable,
        bool isRhsNullable)
    {
        lhs = lhs.AddParens();
        rhs = rhs.AddParens();

        if (vbNode.IsKind(VBasic.SyntaxKind.AndAlsoExpression))
        {
            return ForAndAlsoOperator(vbNode, lhs, rhs, isLhsNullable, isRhsNullable).AddParens();
        }

        if (vbNode.IsKind(VBasic.SyntaxKind.OrElseExpression))
        {
            return ForOrElseOperator(vbNode, lhs, rhs, isLhsNullable, isRhsNullable).AddParens();
        }

        return ForRelationalOperators(vbNode, csBinExp, lhs, rhs, isLhsNullable, isRhsNullable).AddParens();
    }

    /// <summary>
    /// VB lifts an operator C# has no lifted form of (e.g. ^, which becomes Math.Pow) over Nullable operands: Nothing if either operand is, else the operator on their values.
    /// VB evaluates both operands first, so an operand that isn't safely reusable is only evaluated once, in order, through a tuple pattern.
    /// </summary>
    /// <param name="applyToValues">The operator on the operands' values: each a C# operand's value, which may not have the VB operand's type, e.g. int for a Short? Mod</param>
    /// <returns>Null where neither operand is Nullable</returns>
    public ExpressionSyntax? LiftOrNull(VBSyntax.ExpressionSyntax vbLeft, ExpressionSyntax csLeft, VBSyntax.ExpressionSyntax vbRight, ExpressionSyntax csRight,
        Func<ExpressionSyntax, ExpressionSyntax, ExpressionSyntax> applyToValues, TypeSyntax nullableResultType)
    {
        var isLeftNullable = MayBeNothing(vbLeft);
        var isRightNullable = MayBeNothing(vbRight);
        if (!isLeftNullable && !isRightNullable || IsWithinExpressionTree) return null;
        var whenNull = ValidSyntaxFactory.CastExpression(nullableResultType, ValidSyntaxFactory.NullExpression);

        if (IsSafelyReusable(vbLeft) && IsPlainName(csLeft) && IsSafelyReusable(vbRight) && IsPlainName(csRight)) {
            ExpressionSyntax? hasValues = null;
            if (isLeftNullable) hasValues = hasValues.AndHasValue(csLeft);
            if (isRightNullable) hasValues = hasValues.AndHasValue(csRight);
            var leftValue = isLeftNullable ? csLeft.NullableGetValueExpression() : csLeft;
            var rightValue = isRightNullable ? csRight.NullableGetValueExpression() : csRight;
            return hasValues!.Conditional(applyToValues(leftValue, rightValue), whenNull);
        }

        var leftName = ValidSyntaxFactory.IdentifierName(GetArgName(vbLeft));
        var rightName = ValidSyntaxFactory.IdentifierName(GetArgName(vbLeft));
        // Parsed with its spacing, since the formatter otherwise puts each { } of a positional pattern on lines of its own
        var match = (IsPatternExpressionSyntax)SyntaxFactory.ParseExpression($"(l, r) is ({ValuePattern(isLeftNullable)} {leftName}, {ValuePattern(isRightNullable)} {rightName})");
        var operands = SyntaxFactory.TupleExpression(SyntaxFactory.SeparatedList(new[] { SyntaxFactory.Argument(csLeft), SyntaxFactory.Argument(csRight) }));
        return match.WithExpression(operands).Conditional(applyToValues(leftName, rightName), whenNull);
    }

    /// <summary>
    /// VB's = and &lt;&gt; don't match when either side is Nothing. C#'s == does when both are null, and != when only one is.
    /// </summary>
    /// <param name="csReusableLeft">May be used twice, but <paramref name="csRight"/> is always evaluated exactly once</param>
    public ExpressionSyntax MatchWhenNeitherIsNothing(VBSyntax.ExpressionSyntax vbLeft, ExpressionSyntax csReusableLeft, VBSyntax.ExpressionSyntax vbRight, ExpressionSyntax csRight, SyntaxKind equalsOrNotEquals)
    {
        var isNotEquals = equalsOrNotEquals == SyntaxKind.NotEqualsExpression;
        var rightMayBeNothing = MayBeNothing(vbRight);
        var rightHasValue = isNotEquals && rightMayBeNothing ? PatternObject(csRight, vbRight, out csRight) : null;
        ExpressionSyntax comparison = SyntaxFactory.BinaryExpression(equalsOrNotEquals, csReusableLeft, csRight.AddParens());
        if (rightHasValue != null) comparison = rightHasValue.And(comparison);
        return MayBeNothing(vbLeft) && (isNotEquals || rightMayBeNothing) ? comparison.AndHasValue(csReusableLeft) : comparison;
    }

    /// <summary>
    /// A Nullable operand, or Nothing converted to one
    /// </summary>
    private bool MayBeNothing(VBSyntax.ExpressionSyntax vbOperand) =>
        _semanticModel.GetTypeInfo(vbOperand).Type.IsNullable() || IsNothingConvertedToNullable(vbOperand);

    /// <summary>
    /// A constant Nothing of any type (or none), e.g. (Nothing) or DirectCast(Nothing, Object), which VB treats as Nothing, lifting the operator for it
    /// </summary>
    public bool IsNothingConvertedToNullable(VBSyntax.ExpressionSyntax vbNode) =>
        _semanticModel.GetConstantValue(vbNode) is { HasValue: true, Value: null } && _semanticModel.GetTypeInfo(vbNode).ConvertedType.IsNullable();

    /// <summary>
    /// { } matches only a value that isn't null, binding it with the C# operand's own (underlying) type, whatever that is; var matches any value
    /// </summary>
    private static string ValuePattern(bool mayBeNull) => mayBeNull ? "{ }" : "var";

    private bool IsNullable(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, TypeInfo typeInfo)
    {
        return typeInfo.Type.IsNullable() && !csNode.AnyInParens(x => x.HasAnnotation(IsNotNullableAnnotation)) && GetNullabilityWithinBooleanExpression(vbNode) != KnownNullability.NotNull;
    }

    /// <summary>
    /// In a condition, VB lifts a conversion to Boolean and treats Nothing as False.
    /// The converted default value isn't necessarily False (e.g. a user-defined operator), so check for a value rather than using GetValueOrDefault.
    /// </summary>
    public ExpressionSyntax ConvertWhenNotNullElseFalse(VBSyntax.ExpressionSyntax vbExpr, ExpressionSyntax csExpr, Func<ExpressionSyntax, ExpressionSyntax> convertValue)
    {
        var hasValueCheck = HasValue(vbExpr, ref csExpr);
        return hasValueCheck.And(convertValue(csExpr));
    }

    /// <summary>
    /// A pattern variable can't share a name with a local in scope, or in its block (CS0128, CS0136), e.g. a user's own arg1
    /// </summary>
    private string GetArgName(VisualBasicSyntaxNode scope)
    {
        string name;
        do {
            name = $"arg{Interlocked.Increment(ref _argCounter)}";
        } while (!NameGenerator.CS.IsLocalNameFreeInScope(_semanticModel, scope, name));
        return name;
    }

    private ExpressionSyntax? PatternVar(VBSyntax.ExpressionSyntax vbLeft, ExpressionSyntax csLeft, out ExpressionSyntax lhsName)
    {
        if (IsSafelyReusable(vbLeft)) {
            lhsName = csLeft;
            return null;
        } else {
            return PatternVar(csLeft, vbLeft, out lhsName);
        }
    }

    private ExpressionSyntax PatternVar(ExpressionSyntax expr, VisualBasicSyntaxNode scope, out ExpressionSyntax name)
    {
        var arg = GetArgName(scope);
        var identifier = SyntaxFactory.Identifier(arg);
        name = ValidSyntaxFactory.IdentifierName(identifier);

        return SyntaxFactory.IsPatternExpression(expr.AddParensUnlessPrimary(), SyntaxFactory.VarPattern(SyntaxFactory.SingleVariableDesignation(identifier)));
    }

    private ExpressionSyntax PatternObject(ExpressionSyntax expr, VisualBasicSyntaxNode scope, out ExpressionSyntax name)
    {
        var identifier = SyntaxFactory.Identifier(GetArgName(scope));
        name = ValidSyntaxFactory.IdentifierName(identifier);
        var variable = SyntaxFactory.SingleVariableDesignation(identifier);

        var recursivePattern = (RecursivePatternSyntax)NotFormattedIsPattern.Pattern;
        return NotFormattedIsPattern.WithExpression(expr.AddParensUnlessPrimary()).WithPattern(recursivePattern.WithDesignation(variable));
    }

    private ExpressionSyntax NegatedPatternObject(ExpressionSyntax expr, VisualBasicSyntaxNode scope, out ExpressionSyntax name)
    {
        var identifier = SyntaxFactory.Identifier(GetArgName(scope));
        name = ValidSyntaxFactory.IdentifierName(identifier);
        var variable = SyntaxFactory.SingleVariableDesignation(identifier);
        var unaryPattern = (UnaryPatternSyntax)NotFormattedNegatedIsPattern.Pattern;
        var recursivePattern = (RecursivePatternSyntax)unaryPattern.Pattern;

        unaryPattern = unaryPattern.WithPattern(recursivePattern.WithDesignation(variable));
        return NotFormattedNegatedIsPattern.WithExpression(expr.AddParensUnlessPrimary()).WithPattern(unaryPattern);
    }

    private static bool IsSupported(VBasic.SyntaxKind op)
    {
        return op switch {
            VBasic.SyntaxKind.EqualsExpression => true,
            VBasic.SyntaxKind.NotEqualsExpression => true,
            VBasic.SyntaxKind.GreaterThanExpression => true,
            VBasic.SyntaxKind.GreaterThanOrEqualExpression => true,
            VBasic.SyntaxKind.LessThanExpression => true,
            VBasic.SyntaxKind.LessThanOrEqualExpression => true,
            VBasic.SyntaxKind.OrElseExpression => true,
            VBasic.SyntaxKind.AndAlsoExpression => true,
            _ => false
        };
    }

    private ExpressionSyntax ForAndAlsoOperator(VBSyntax.BinaryExpressionSyntax vbNode,
        ExpressionSyntax lhs, ExpressionSyntax rhs,
        bool isLhsNullable, bool isRhsNullable)
    {
        var lhsPattern = PatternVar(vbNode.Left, lhs, out var lhsName);

        if (vbNode.AlwaysHasBooleanTypeInCSharp()) {
            if (!isLhsNullable) {
                return lhs.And(rhs.GetValueOrDefault());
            }
            if (!isRhsNullable) {
                return lhsPattern.AndHasNoValue(lhsName).OrIsTrue(lhsName).And(rhs).AndHasValue(lhsName);
            }
            return FullAndExpression(vbNode.Right, rhs).EqualsTrue();
        }

        if (!isLhsNullable) {
            return lhs.Conditional(rhs, False);
        }
        if (!isRhsNullable) {
            return lhsPattern.AndHasValue(lhsName).AndIsFalse(lhsName).Conditional(False, rhs.Conditional(lhsName, False));
        }
        return FullAndExpression(vbNode.Right, rhs);

        ExpressionSyntax FullAndExpression(VBSyntax.ExpressionSyntax vbExpr, ExpressionSyntax rhsName)
        {
            var rhsPattern = HasValue(vbExpr, ref rhsName);
            return lhsPattern.AndHasValue(lhsName).AndIsFalse(lhsName)
                .Conditional(False, rhsPattern.Negate().Conditional(Null, rhsName.Conditional(lhsName, False)));
        }
    }

    private ExpressionSyntax ForOrElseOperator(VBSyntax.BinaryExpressionSyntax vbNode,
        ExpressionSyntax lhs, ExpressionSyntax rhs, bool isLhsNullable, bool isRhsNullable)
    {
        if (vbNode.AlwaysHasBooleanTypeInCSharp()) {
            if (!isLhsNullable) {
                return lhs.Or(rhs.GetValueOrDefault());
            }
            return !isRhsNullable ?
                lhs.GetValueOrDefault().Or(rhs) :
                lhs.GetValueOrDefault().Or(rhs.GetValueOrDefault());
        }

        if (!isLhsNullable) {
            return lhs.Conditional(True, rhs);
        }

        var lhsPattern = PatternVar(vbNode.Left, lhs, out var lhsName);

        var rhsPattern = NegatedPatternObject(rhs, vbNode, out var rhsName);

        var whenFalse = !isRhsNullable ?
            rhs.Conditional(True, lhsName) :
            rhsPattern.Conditional(Null, rhsName.Conditional(True, lhsName));

        return lhsPattern.And(lhsName.GetValueOrDefault()).Conditional(True, whenFalse);
    }

    private ExpressionSyntax ForRelationalOperators(VBSyntax.BinaryExpressionSyntax vbNode,
        BinaryExpressionSyntax csNode, ExpressionSyntax lhs, ExpressionSyntax rhs,
        bool isLhsNullable, bool isRhsNullable)
    {
        if (vbNode.IsOnlyTestedForTrue(_semanticModel) && IsLiftedOperatorFalseWhenVbIsNothing(vbNode, isLhsNullable, isRhsNullable)) {
            return csNode.WithAdditionalAnnotations(IsNotNullableAnnotation, CSharpUtil.MayCompareNullAnnotation);
        }
        if (IsNegationOnlyTestedForTrue(vbNode) && IsLiftedOrderingWithTotalOrder(vbNode)) {
            var negated = SyntaxFactory.BinaryExpression(CSharpUtil.NegateRelationalOperator(csNode.Kind()), csNode.Left, csNode.Right);
            return negated.WithAdditionalAnnotations(IsNotNullableAnnotation, CSharpUtil.MayCompareNullAnnotation, NegatedForParentNotAnnotation);
        }

        ExpressionSyntax? lhsName = lhs, rhsName = rhs;
        var lhsReusable = IsSafelyReusable(vbNode.Left);
        var rhsReusable = IsSafelyReusable(vbNode.Right);
        List<(bool ExecutionOptional, ExpressionSyntax Expr)> conditions = new(3);

        // Ensure both sides executed even if other side null check is false - it's important this goes first since the sort is stable and this needs to happen in all cases
        if (isLhsNullable && !rhsReusable) {
            conditions.Add((false, PatternVar(rhsName, vbNode, out rhsName)));
            rhsReusable = true;
        } else if (isRhsNullable && !lhsReusable) {
            conditions.Add((false, PatternVar(lhsName, vbNode, out lhsName)));
            lhsReusable = true;
        }

        if (isLhsNullable) {
            var lhsCondition = HasValue(lhsReusable, vbNode, ref lhsName);
            conditions.Add((lhsReusable, lhsCondition));
        }
        if (isRhsNullable) {
            var rhsCondition = HasValue(rhsReusable, vbNode, ref rhsName);
            conditions.Add((rhsReusable, rhsCondition));
        }

        // Ensure expressions/properties with side effects are evaluated the same number of times as before
        conditions.Sort((a, b) => a.ExecutionOptional.CompareTo(b.ExecutionOptional));
        var notNullCondition = conditions.Skip(1)
            .Aggregate(conditions.ElementAtOrDefault(0).Expr, (current, condition) => current.And(condition.Expr));

        var bin = lhsName.Bin(rhsName, csNode.Kind());

        if (vbNode.AlwaysHasBooleanTypeInCSharp()) {
            return notNullCondition is null ? bin : notNullCondition.And(bin);
        }

        return notNullCondition is null ? bin : notNullCondition.Conditional(bin, Null);
    }

    private bool IsNegationOnlyTestedForTrue(VBSyntax.BinaryExpressionSyntax vbNode) =>
        vbNode.OutermostParenthesizedOrSelf().Parent is VBSyntax.UnaryExpressionSyntax not && not.IsKind(VBasic.SyntaxKind.NotExpression) &&
        not.IsOnlyTestedForTrue(_semanticModel);

    /// <summary>
    /// Where VB's Not of a comparison is only tested for True, the lifted opposite comparison is equivalent: both are false when an operand is Nothing.
    /// That needs every pair of values to be ordered, which isn't the case for floating point NaN.
    /// C# has no ordering operators for bool, and a structure's user-defined operators needn't be a total order.
    /// </summary>
    private bool IsLiftedOrderingWithTotalOrder(VBSyntax.BinaryExpressionSyntax vbNode) =>
        vbNode.IsOrderingComparison() && HasTotalOrder(_semanticModel.GetTypeInfo(vbNode.Left).ConvertedType) && HasTotalOrder(_semanticModel.GetTypeInfo(vbNode.Right).ConvertedType);

    private static bool HasTotalOrder(ITypeSymbol? type) =>
        (type?.GetNullableUnderlyingType() ?? type) is { IsValueType: true } valueType &&
        (valueType.TypeKind == TypeKind.Enum || valueType.SpecialType is not (SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Boolean or SpecialType.None));

    /// <summary>
    /// C#'s lifted relational operators are false when an operand is null, as is its lifted == unless both are null
    /// </summary>
    private static bool IsLiftedOperatorFalseWhenVbIsNothing(VBSyntax.BinaryExpressionSyntax vbNode, bool isLhsNullable, bool isRhsNullable) =>
        vbNode.IsOrderingComparison() || vbNode.IsKind(VBasic.SyntaxKind.EqualsExpression) && !(isLhsNullable && isRhsNullable);

    /// <remarks>
    /// The C# may be more than the VB node converts to, e.g. a compound assignment's lhs op rhs converted for its right side's node, so it must be a plain name too
    /// </remarks>
    private ExpressionSyntax HasValue(VBasic.Syntax.ExpressionSyntax vbNode, ref ExpressionSyntax csName) => HasValue(IsSafelyReusable(vbNode) && IsPlainName(csName), vbNode, ref csName);

    private static bool IsPlainName(ExpressionSyntax csExpression) => csExpression.SkipIntoParens() switch {
        IdentifierNameSyntax or LiteralExpressionSyntax or ThisExpressionSyntax => true,
        MemberAccessExpressionSyntax memberAccess => IsPlainName(memberAccess.Expression),
        _ => false
    };
    private ExpressionSyntax HasValue(bool reusable, VisualBasicSyntaxNode scope, ref ExpressionSyntax csName)
    {
        if (reusable) {
            var nullableHasValueExpression = csName.NullableHasValueExpression();
            csName = csName.NullableGetValueExpression();
            return nullableHasValueExpression;
        } else {
            return PatternObject(csName, scope, out csName);
        }
    }

    private bool IsSafelyReusable(VBasic.Syntax.ExpressionSyntax e)
    {
        // In general, you can't rely on an expression tree to safely reuse properties (e.g. it may be compiled to SQL and use it 0 times)
        // Since the code to guarantee the same reuse would be very complex and often not useful (e.g. pulling out methods to compose expressions), we just don't guarantee it
        // This is a trade off, see https://github.com/icsharpcode/CodeConverter/blob/master/.github/CONTRIBUTING.md#deciding-what-the-output-should-be
        if (IsWithinExpressionTree) return true;
        e = e.SkipIntoParens();
        if (e is VBSyntax.LiteralExpressionSyntax) return true;
        var symbolInfo = VBasic.VisualBasicExtensions.GetSymbolInfo(_semanticModel, e);
        if (symbolInfo.Symbol is not { } s) return false;
        return s.IsKind(SymbolKind.Local) || s.IsKind(SymbolKind.Field) || s.IsKind(SymbolKind.Parameter);
    }

    private KnownNullability? GetNullabilityWithinBooleanExpression(VBSyntax.ExpressionSyntax original)
    {
        if (original.SkipIntoParens() is not VBSyntax.IdentifierNameSyntax {Identifier.Text: { } nameText}) {
            return IsNonNullExpressionType(original) ? KnownNullability.NotNull : null;
        }
        for (VBSyntax.ExpressionSyntax? currentNode = original.Parent?.Parent as VBSyntax.ExpressionSyntax, childNode = original.Parent as VBSyntax.ExpressionSyntax;
             currentNode is VBSyntax.BinaryExpressionSyntax {Left: var l, OperatorToken: var op, Right: var r};
             currentNode = currentNode.Parent as VBSyntax.ExpressionSyntax) {

            if (r == childNode) {
                if (op.IsKind(VBasic.SyntaxKind.AndAlsoKeyword)) {
                    // Look inside left knowing it'd be true if we evaluate the right
                    if (GetNullabilityWithinBooleanExpression(nameText, l, true) is {} knownNullability) {
                        return knownNullability;
                    }
                }

                if (op.IsKind(VBasic.SyntaxKind.OrElseKeyword)) {
                    // Look inside left knowing it'd be false if we evaluate the right
                    if (GetNullabilityWithinBooleanExpression(nameText, l, false) is { } knownNullability) {
                        return knownNullability;
                    }
                }
            }

            childNode = currentNode;
        }

        return null;
    }

    private static bool IsNonNullExpressionType(VBSyntax.ExpressionSyntax original)
    {
        original = original.SkipIntoParens();
        return original is VBSyntax.ObjectCreationExpressionSyntax || original is VBSyntax.LiteralExpressionSyntax l && !l.IsKind(VBasic.SyntaxKind.NothingLiteralExpression);
    }

    private KnownNullability? GetNullabilityWithinBooleanExpression(string identifierText, VBSyntax.ExpressionSyntax expression, bool expressionResult)
    {
        return expression switch {
            VBSyntax.MemberAccessExpressionSyntax {Name.Identifier.Text: { } memberText, Expression: VBSyntax.IdentifierNameSyntax {Identifier.Text: { } checkedIdentifierText}}
                when memberText.Equals("HasValue", StringComparison.OrdinalIgnoreCase) && checkedIdentifierText.Equals(identifierText, StringComparison.OrdinalIgnoreCase) =>
                expressionResult ? KnownNullability.NotNull : KnownNullability.Null,
            VBSyntax.BinaryExpressionSyntax bin => GetNullabilityWithinBinaryExpression(identifierText, bin, expressionResult),
            VBSyntax.UnaryExpressionSyntax un when un.OperatorToken.IsKind(VBasic.SyntaxKind.NotKeyword) => GetNullabilityWithinBooleanExpression(identifierText, un.Operand, !expressionResult),
            _ => null
        };
    }

    private KnownNullability? GetNullabilityWithinBinaryExpression(string identifierText, VBSyntax.BinaryExpressionSyntax bin, bool expressionResult)
    {
        if (bin.OperatorToken.IsKind(VBasic.SyntaxKind.IsKeyword) && ContainsIdentifierAndNothing(bin.Left, bin.Right, identifierText)) {
            return expressionResult ? KnownNullability.Null : KnownNullability.NotNull;
        } else if (bin.OperatorToken.IsKind(VBasic.SyntaxKind.IsNotKeyword) && ContainsIdentifierAndNothing(bin.Left, bin.Right, identifierText)) {
            return expressionResult ? KnownNullability.NotNull : KnownNullability.Null;
        } else if (bin.OperatorToken.IsKind(VBasic.SyntaxKind.AndAlsoKeyword) || bin.OperatorToken.IsKind(VBasic.SyntaxKind.AndKeyword)) {
            return GetNullabilityWithinBooleanExpression(identifierText, bin.Left, expressionResult) ?? GetNullabilityWithinBooleanExpression(identifierText, bin.Right, expressionResult);
        } else if (bin.OperatorToken.IsKind(VBasic.SyntaxKind.OrElseKeyword) || bin.OperatorToken.IsKind(VBasic.SyntaxKind.OrKeyword)) {
            var left = GetNullabilityWithinBooleanExpression(identifierText, bin.Left, expressionResult);
            var right = GetNullabilityWithinBooleanExpression(identifierText, bin.Right, expressionResult);
            return left == right ? left : null;
        }
        return null;
    }

    private static bool ContainsIdentifierAndNothing(VBSyntax.ExpressionSyntax l, VBSyntax.ExpressionSyntax r, string requiredIdentifierText)
    {
        return MatchesIdentifier(l) && MatchesNothing(r) || MatchesNothing(l) && MatchesIdentifier(r);

        bool MatchesNothing(VBSyntax.ExpressionSyntax expr) =>
            expr.SkipIntoParens().IsKind(VBasic.SyntaxKind.NothingLiteralExpression);

        bool MatchesIdentifier(VBSyntax.ExpressionSyntax expr) =>
            expr.SkipIntoParens() is VBSyntax.IdentifierNameSyntax {Identifier.Text: { } identifierTextToCheck} && requiredIdentifierText.Equals(identifierTextToCheck, StringComparison.OrdinalIgnoreCase);
    }
}

internal static class NullableTypesLogicExtensions
{
    public static ExpressionSyntax GetValueOrDefault(this ExpressionSyntax node) => SyntaxFactory.InvocationExpression(SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, node.AddParens(), ValidSyntaxFactory.IdentifierName("GetValueOrDefault")));
    public static ExpressionSyntax Negate(this ExpressionSyntax node) => SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, node.AddParens());

    public static ExpressionSyntax And(this ExpressionSyntax? a, ExpressionSyntax b) => a is null ? b : SyntaxFactory.BinaryExpression(SyntaxKind.LogicalAndExpression, a.AddParens(), b.AddParens()).AddParens();
    public static ExpressionSyntax AndHasValue(this ExpressionSyntax? a, ExpressionSyntax b) => And(a, b.NullableHasValueExpression());
    public static ExpressionSyntax AndHasNoValue(this ExpressionSyntax? a, ExpressionSyntax b) => And(a, b.NullableHasValueExpression().Negate());
    public static ExpressionSyntax AndIsFalse(this ExpressionSyntax? a, ExpressionSyntax b) => And(a, b.NullableGetValueExpression().Negate());

    public static ExpressionSyntax Or(this ExpressionSyntax a, ExpressionSyntax b) => SyntaxFactory.BinaryExpression(SyntaxKind.LogicalOrExpression, a.AddParens(), b.AddParens()).AddParens();
    public static ExpressionSyntax OrIsTrue(this ExpressionSyntax a, ExpressionSyntax b) => Or(a, b.NullableGetValueExpression());

    public static ExpressionSyntax Conditional(this ExpressionSyntax condition, ExpressionSyntax whenTrue, ExpressionSyntax whenFalse) => SyntaxFactory.ConditionalExpression(condition.AddParens(), whenTrue.AddParens(), whenFalse.AddParens()).AddParens();
    public static ExpressionSyntax Bin(this ExpressionSyntax a, ExpressionSyntax b, SyntaxKind op) => SyntaxFactory.BinaryExpression(op, a.AddParens(), b.AddParens()).AddParens();
    public static ExpressionSyntax EqualsTrue(this ExpressionSyntax a) => SyntaxFactory.BinaryExpression(SyntaxKind.EqualsExpression, a.AddParens(), LiteralConversions.GetLiteralExpression(true)).AddParens();
}