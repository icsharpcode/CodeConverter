#nullable enable
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualBasic.CompilerServices;
using SyntaxFactory = Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using SyntaxKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;
using VBSyntaxKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;

namespace ICSharpCode.CodeConverter.CSharp;

/// <summary>
/// The equals and not equals operators in Visual Basic call ConditionalCompareObjectEqual.
/// This method allows a sort of best effort comparison of different types.
/// There are therefore some surprising results such as "" = Nothing being true.
/// Here we try to coerce the arguments for the CSharp equals method to get as close to the runtime behaviour as possible without inlining hundreds of lines of code.
/// </summary>
internal class VisualBasicEqualityComparison
{
    private readonly SemanticModel _semanticModel;

    public IQueryTracker? QueryTracker { get; set; }
    private bool IsWithinExpressionTree => QueryTracker?.IsWithinExpressionTree == true;
    public VisualBasicEqualityComparison(SemanticModel semanticModel, HashSet<string> extraUsingDirectives)
    {
        ExtraUsingDirectives = extraUsingDirectives;
        _semanticModel = semanticModel;
    }

    public enum RequiredType
    {
        None,
        StringOnly,
        Object
    }

    public enum ComparisonKind
    {
        Unknown,
        LessThan,
        LessThanOrEqual,
        Equals,
        NotEquals,
        GreaterThanOrEqual,
        GreaterThan,
    }

    public bool OptionCompareTextCaseInsensitive { get; set; }

    public LiteralExpressionSyntax OptionCompareTextCaseInsensitiveBoolExpression {
        get {
            var compareTextKind = OptionCompareTextCaseInsensitive ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression;
            return SyntaxFactory.LiteralExpression(compareTextKind);
        }
    }

    public ExpressionSyntax CompareMethodExpression {
        get {
            var compareTextKind = OptionCompareTextCaseInsensitive ? "Text" : "Binary";
            var compareMethod = ValidSyntaxFactory.MemberAccess(nameof(Microsoft), nameof(Microsoft.VisualBasic), "CompareMethod", compareTextKind);
            return compareMethod;
        }
    }

    public HashSet<string> ExtraUsingDirectives { get; }

    public RequiredType GetObjectEqualityType(VBSyntax.BinaryExpressionSyntax node, TypeInfo leftType, TypeInfo rightType)
    {
        if (IsWithinExpressionTree) return RequiredType.None;
        var typeInfos = new[] { leftType, rightType };
        if (!node.IsKind(VBasic.SyntaxKind.EqualsExpression, VBasic.SyntaxKind.NotEqualsExpression)) {
            return RequiredType.None;
        }
        return GetObjectEqualityType(typeInfos);
    }

    public RequiredType GetObjectEqualityType(params TypeInfo[] typeInfos)
    {
        bool requiresVbEqualityCheck = typeInfos.Any(t => t.Type?.SpecialType == SpecialType.System_Object);

        if (typeInfos.All(
                t => t.Type == null || t.Type.SpecialType == SpecialType.System_String ||
                     t.Type.SpecialType == SpecialType.System_Char ||
                     t.Type.IsArrayOf(SpecialType.System_Char) ) ) {
            return RequiredType.StringOnly;
        }

        return requiresVbEqualityCheck ? RequiredType.Object : RequiredType.None;
    }


    public (ExpressionSyntax lhs, ExpressionSyntax rhs) VbCoerceToNonNullString(VBSyntax.ExpressionSyntax vbLeft, ExpressionSyntax csLeft, TypeInfo lhsTypeInfo, bool leftKnownNotNull, VBSyntax.ExpressionSyntax vbRight, ExpressionSyntax csRight, TypeInfo rhsTypeInfo, bool rightKnownNotNull)
    {
        if (IsNonEmptyStringLiteral(vbLeft) || IsNonEmptyStringLiteral(vbRight)) {
            // If one of the strings is "foo", the other string won't equal it if it's null or empty, so it doesn't matter which one we use in comparison
            return (AsString(vbLeft, csLeft, lhsTypeInfo, leftKnownNotNull), AsString(vbRight, csRight, rhsTypeInfo, rightKnownNotNull));
        }
        return (VbCoerceToNonNullString(vbLeft, csLeft, lhsTypeInfo, leftKnownNotNull), VbCoerceToNonNullString(vbRight, csRight, rhsTypeInfo, rightKnownNotNull));
    }

    private ExpressionSyntax AsString(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, TypeInfo typeInfo, bool knownNotNull) =>
        knownNotNull || !CanBeNull(vbNode) ? csNode : VbCoerceToString(csNode, typeInfo);

    private static bool IsNonEmptyStringLiteral(VBSyntax.ExpressionSyntax vbExpr)
    {
        vbExpr = vbExpr.SkipIntoParens();
        return vbExpr.IsKind(VBSyntaxKind.StringLiteralExpression) && vbExpr is VBSyntax.LiteralExpressionSyntax literal && !IsEmptyString(literal);
    }

    public ExpressionSyntax VbCoerceToNonNullString(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, TypeInfo typeInfo, bool knownNotNull = false)
    {
        if (IsNothingOrEmpty(vbNode)) {
            return EmptyStringExpression();
        }

        if (knownNotNull || !CanBeNull(vbNode)) {
            return csNode;
        }

        csNode = typeInfo.Type?.SpecialType switch {
            SpecialType.System_Char => csNode,
            SpecialType.System_String => Coalesce(csNode, EmptyStringExpression()).AddParens(),
            _ => Coalesce(csNode, EmptyCharArrayExpression())
        };

        return VbCoerceToString(csNode, typeInfo);
    }

    private static ExpressionSyntax VbCoerceToString(ExpressionSyntax csNode, TypeInfo typeInfo)
    {
        return typeInfo.Type?.SpecialType switch
        {
            null or SpecialType.System_String => csNode, // Nothing has no type
            SpecialType.System_Char => SyntaxFactory.InvocationExpression(ValidSyntaxFactory.MemberAccess(csNode.AddParens(), nameof(ToString))),
            _ => NewStringFromArg(csNode)
        };
    }

    private bool CanBeNull(VBSyntax.ExpressionSyntax vbNode)
    {
        if (vbNode.IsKind(VBSyntaxKind.StringLiteralExpression)) return false;
        var constantAnalysis = _semanticModel.GetConstantValue(vbNode);
        if (constantAnalysis.HasValue && constantAnalysis.Value != null) return false;
        return true;
    }


    private static ExpressionSyntax Coalesce(ExpressionSyntax lhs, ExpressionSyntax emptyString)
    {
        return SyntaxFactory.BinaryExpression(SyntaxKind.CoalesceExpression, lhs, emptyString);
    }

    private static ExpressionSyntax EmptyCharArrayExpression()
    {
        var literalExpressionSyntax =
            SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(0));
        var arrayRankSpecifierSyntax = ArrayRankSpecifier(literalExpressionSyntax);
        var arrayTypeSyntax = CharArrayType().WithRankSpecifiers(arrayRankSpecifierSyntax);
        return SyntaxFactory.ArrayCreationExpression(arrayTypeSyntax);
    }

    private static SyntaxList<ArrayRankSpecifierSyntax> ArrayRankSpecifier(ExpressionSyntax expressionSyntax)
    {
        var literalExpressionSyntaxList = SyntaxFactory.SingletonSeparatedList(expressionSyntax);
        var arrayRankSpecifierSyntax = SyntaxFactory.ArrayRankSpecifier(literalExpressionSyntaxList);
        return SyntaxFactory.SingletonList(arrayRankSpecifierSyntax);
    }

    private static ArrayTypeSyntax CharArrayType()
    {
        return SyntaxFactory.ArrayType(SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.CharKeyword)));
    }

    private static ExpressionSyntax EmptyStringExpression()
    {
        return SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(""));
    }

    private static ObjectCreationExpressionSyntax NewStringFromArg(ExpressionSyntax lhs)
    {
        return SyntaxFactory.ObjectCreationExpression(
            SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.StringKeyword)),
            ExpressionSyntaxExtensions.CreateArgList(lhs), default(InitializerExpressionSyntax));
    }

    /// <summary>
    /// VB converts the Char to a String to compare it with a String. That String is never null or empty, so it doesn't matter whether the other one is.
    /// Comparing with a literal of one character gives the same result as comparing the characters.
    /// </summary>
    public static (ExpressionSyntax csLeft, ExpressionSyntax csRight) AdjustForVbCharAndStringComparison(
        VBSyntax.BinaryExpressionSyntax node, ExpressionSyntax csLeft, TypeInfo lhsTypeInfo, ExpressionSyntax csRight, TypeInfo rhsTypeInfo)
    {
        if (TypeConversionAnalyzer.ConvertStringToCharLiteral(node.Right, lhsTypeInfo.Type, out var rightChar)) return (csLeft, LiteralConversions.GetLiteralExpression(rightChar).WithTriviaFrom(csRight));
        if (TypeConversionAnalyzer.ConvertStringToCharLiteral(node.Left, rhsTypeInfo.Type, out var leftChar)) return (LiteralConversions.GetLiteralExpression(leftChar).WithTriviaFrom(csLeft), csRight);
        return (VbCoerceToString(csLeft, lhsTypeInfo), VbCoerceToString(csRight, rhsTypeInfo));
    }

    public bool TryConvertToNullOrEmptyCheck(VBSyntax.BinaryExpressionSyntax node, ExpressionSyntax lhs,
        ExpressionSyntax rhs, TypeInfo lhsTypeInfo, TypeInfo rhsTypeInfo, out CSharpSyntaxNode? visitBinaryExpression)
    {
        bool lhsEmpty = IsNothingOrEmpty(node.Left);
        bool rhsEmpty = IsNothingOrEmpty(node.Right);

        if (lhsEmpty || rhsEmpty)
        {
            var arg = lhsEmpty ? rhs : lhs;
            var argType = lhsEmpty ? rhsTypeInfo : lhsTypeInfo;

            if (OptionCompareTextCaseInsensitive)
            {
                visitBinaryExpression = null;
                return false;
            }

            if (argType.Type?.SpecialType == SpecialType.System_Char) {
                // char = "" in VB means char == '\0' (char.MinValue) in C#
                var charMinValue = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.CharKeyword)),
                    ValidSyntaxFactory.IdentifierName("MinValue"));
                var equalityKind = node.IsKind(VBasic.SyntaxKind.NotEqualsExpression) ? SyntaxKind.NotEqualsExpression : SyntaxKind.EqualsExpression;
                var opToken = SyntaxFactory.Token(node.IsKind(VBasic.SyntaxKind.NotEqualsExpression) ? SyntaxKind.ExclamationEqualsToken : SyntaxKind.EqualsEqualsToken);
                visitBinaryExpression = SyntaxFactory.BinaryExpression(equalityKind, arg, opToken, charMinValue);
                return true;
            }

            if (argType.Type?.SpecialType != SpecialType.System_String && argType.Type?.SpecialType != SpecialType.System_Object) {
                visitBinaryExpression = null;
                return false;
            }

            var nullOrEmpty = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.StringKeyword)),
                    ValidSyntaxFactory.IdentifierName("IsNullOrEmpty")),
                SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(new[]
                    {SyntaxFactory.Argument(arg)})));
            {
                visitBinaryExpression = NegateIfNeeded(node, nullOrEmpty);
                return true;
            }
        }

        visitBinaryExpression = null;
        return false;
    }

    public bool IsNothingOrEmpty(VBSyntax.ExpressionSyntax expressionSyntax)
    {
        expressionSyntax = expressionSyntax.SkipIntoParens();

        if (expressionSyntax is VBSyntax.LiteralExpressionSyntax les &&
            (les.IsKind(VBSyntaxKind.NothingLiteralExpression) || IsEmptyString(les))) {
            return true;
        }

        bool IsStringEmptyExpression() =>
            expressionSyntax is VBSyntax.MemberAccessExpressionSyntax memberAccess && memberAccess.IsKind(VBSyntaxKind.SimpleMemberAccessExpression) &&
            memberAccess.Expression is VBSyntax.PredefinedTypeSyntax predefinedType && predefinedType.Keyword.IsKind(VBSyntaxKind.StringKeyword) &&
            memberAccess.Name.Identifier.ValueText.Equals("Empty", StringComparison.OrdinalIgnoreCase);

        if (IsStringEmptyExpression()) {
            return true;
        }

        var constantAnalysis = _semanticModel.GetConstantValue(expressionSyntax);
        return constantAnalysis.HasValue && (constantAnalysis.Value == null || constantAnalysis.Value as string == "");


    }

    private static bool IsEmptyString(VBSyntax.LiteralExpressionSyntax les)
    {
        return les.IsKind(VBSyntaxKind.StringLiteralExpression) && string.IsNullOrEmpty(les.Token.ValueText);
    }

    private static ExpressionSyntax NegateIfNeeded(VBSyntax.BinaryExpressionSyntax node, InvocationExpressionSyntax positiveExpression)
    {
        return node.IsKind(VBasic.SyntaxKind.NotEqualsExpression)
            ? Negate(positiveExpression)
            : positiveExpression;
    }

    private static PrefixUnaryExpressionSyntax Negate(InvocationExpressionSyntax positiveExpression)
    {
        return SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, positiveExpression);
    }

    public (ExpressionSyntax csLeft, ExpressionSyntax csRight) AdjustForVbStringComparison(VBSyntax.ExpressionSyntax vbLeft, ExpressionSyntax csLeft, TypeInfo lhsTypeInfo, bool leftKnownNotNull, VBSyntax.ExpressionSyntax vbRight, ExpressionSyntax csRight, TypeInfo rhsTypeInfo, bool rightKnownNotNull)
    {
        return OptionCompareTextCaseInsensitive
            ? (CompareString(csLeft, lhsTypeInfo, csRight, rhsTypeInfo), LiteralConversions.GetLiteralExpression(0))
            : VbCoerceToNonNullString(vbLeft, csLeft, lhsTypeInfo, leftKnownNotNull, vbRight, csRight, rhsTypeInfo, rightKnownNotNull);
    }

    public ExpressionSyntax CompareString(ExpressionSyntax lhs, TypeInfo lhsTypeInfo, ExpressionSyntax rhs, TypeInfo rhsTypeInfo) =>
        InvokeComparisonOperator(nameof(Operators.CompareString), VbCoerceToString(lhs, lhsTypeInfo), VbCoerceToString(rhs, rhsTypeInfo));

    /// <summary>
    /// C# has no relational operators for strings. The comparison finds null equal to "", as VB does.
    /// </summary>
    /// <param name="convertedCase">The value of a Case, already converted to a string</param>
    public ExpressionSyntax CompareSwitchValueWithString(ExpressionSyntax switchValue, TypeInfo switchTypeInfo, ExpressionSyntax convertedCase, bool caseIsLeft)
    {
        // Otherwise the switch expression has already been converted
        if (OptionCompareTextCaseInsensitive) switchValue = VbCoerceToString(switchValue, switchTypeInfo);
        return caseIsLeft
            ? InvokeComparisonOperator(nameof(Operators.CompareString), convertedCase, switchValue)
            : InvokeComparisonOperator(nameof(Operators.CompareString), switchValue, convertedCase);
    }

    public ExpressionSyntax GetFullExpressionForVbObjectComparison(ExpressionSyntax lhs, ExpressionSyntax rhs, ComparisonKind comparisonKind, bool negate = false)
    {
        var compareObject = InvokeComparisonOperator(GetOperationName(comparisonKind), lhs, rhs);
        return negate ? Negate(compareObject) : compareObject;
    }

    private InvocationExpressionSyntax InvokeComparisonOperator(string methodName, ExpressionSyntax lhs, ExpressionSyntax rhs)
    {
        ExtraUsingDirectives.Add("Microsoft.VisualBasic.CompilerServices");
        return SyntaxFactory.InvocationExpression(ValidSyntaxFactory.MemberAccess(nameof(Operators), methodName),
            ExpressionSyntaxExtensions.CreateArgList(lhs, rhs, OptionCompareTextCaseInsensitiveBoolExpression));
    }

    private static string GetOperationName(ComparisonKind comparisonKind) => comparisonKind switch {
        ComparisonKind.LessThan => nameof(Operators.ConditionalCompareObjectLess),
        ComparisonKind.LessThanOrEqual => nameof(Operators.ConditionalCompareObjectLessEqual),
        ComparisonKind.Equals => nameof(Operators.ConditionalCompareObjectEqual),
        ComparisonKind.NotEquals => nameof(Operators.ConditionalCompareObjectNotEqual),
        ComparisonKind.GreaterThanOrEqual => nameof(Operators.ConditionalCompareObjectGreaterEqual),
        ComparisonKind.GreaterThan => nameof(Operators.ConditionalCompareObjectGreater),
        _ => throw new ArgumentOutOfRangeException(nameof(comparisonKind), comparisonKind, null)
    };
}