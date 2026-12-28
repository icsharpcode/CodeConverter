using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.Operations;

namespace ICSharpCode.CodeConverter.CSharp;

/// <summary>
/// VB's intrinsic operators on Byte, SByte, Short and UShort give a result of that type (or its nullable),
/// whereas C# promotes such operands to int, so the converted expression is an int.
/// That int can be out of the VB type's range: for a Byte of 200, VB's <c>b + b</c> throws where C#'s gives 400, and VB's <c>Not</c> gives 55 where C#'s <c>~</c> gives -201.
/// This decides where the int must be cast back to the VB type, so the cast is added where the operator is converted, whatever consumes it.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A result that may be out of range is always cast. The output is checked for overflow like VB, so that throws where VB does, except for Not and &lt;&lt;, which never throw in VB, so wrap (see <see cref="MayWrap"/>).</item>
/// <item>A result always in range needs no cast where converting the int gives the same as converting the VB type: as an operand of another intrinsic operator (C# promotes it anyway),
/// or converted to another numeric type (or enum), String or Boolean, or switched on by Select Case. That includes explicit conversions such as CInt, whose target type is what counts.</item>
/// <item>Anything else needs the cast: e.g. the VB type itself (a lambda return, an array element), Object (boxing), an enum, or a user-defined conversion.</item>
/// </list>
/// Where no cast is needed, <see cref="GetCSharpTypeOrNull"/> tells the conversion to the target that the source is an int.
/// VB spec: https://learn.microsoft.com/dotnet/visual-basic/reference/language-specification/expressions#operator-types
/// C# spec: https://learn.microsoft.com/dotnet/csharp/language-reference/language-specification/expressions#12473-binary-numeric-promotions
/// </remarks>
internal class SmallIntegerOperatorPromotion
{
    private static readonly VBasic.SyntaxKind[] PromotingOperatorKinds = {
        VBasic.SyntaxKind.AddExpression, VBasic.SyntaxKind.SubtractExpression, VBasic.SyntaxKind.MultiplyExpression,
        VBasic.SyntaxKind.IntegerDivideExpression, VBasic.SyntaxKind.ModuloExpression,
        VBasic.SyntaxKind.AndExpression, VBasic.SyntaxKind.OrExpression, VBasic.SyntaxKind.ExclusiveOrExpression,
        VBasic.SyntaxKind.LeftShiftExpression, VBasic.SyntaxKind.RightShiftExpression,
        VBasic.SyntaxKind.UnaryMinusExpression, VBasic.SyntaxKind.UnaryPlusExpression, VBasic.SyntaxKind.NotExpression
    };

    private readonly SemanticModel _semanticModel;

    public SmallIntegerOperatorPromotion(SemanticModel semanticModel) => _semanticModel = semanticModel;

    /// <summary>
    /// Whether the C# conversion of <paramref name="vbNode"/> is a promoted int that must be cast back to its VB type
    /// </summary>
    public bool NeedsCastToVbType(VBSyntax.ExpressionSyntax vbNode) =>
        GetPromotedTypeOrNull(vbNode) is { } vbType && !IsWrappedByAnd(vbNode, vbType) &&
        !(IsResultInRange(vbNode.SkipIntoParens()) && AcceptsPromotedValue(vbNode.OutermostParenthesizedOrSelf(), vbType));

    /// <summary>
    /// VB's Not and &lt;&lt; drop the bits that don't fit rather than throwing
    /// </summary>
    public bool MayWrap(VBSyntax.ExpressionSyntax vbNode) =>
        vbNode.IsKind(VBasic.SyntaxKind.NotExpression, VBasic.SyntaxKind.LeftShiftExpression) && GetPromotedTypeOrNull(vbNode) != null && !IsResultInRange(vbNode);

    /// <summary>
    /// The bits VB's Not or &lt;&lt; would drop are all cleared by an And with an unsigned value that's in range, e.g. <c>flags &amp; ~mask</c>
    /// </summary>
    private bool IsWrappedByAnd(VBSyntax.ExpressionSyntax vbNode, ITypeSymbol vbType)
    {
        var outermost = vbNode.OutermostParenthesizedOrSelf();
        return outermost.Parent is VBSyntax.BinaryExpressionSyntax and && and.IsKind(VBasic.SyntaxKind.AndExpression) &&
               GetPromotedTypeOrNull(and) != null && IsSameUnderlyingType(and, vbNode) && !IsSigned(vbType) && MayWrap(vbNode.SkipIntoParens()) &&
               (and.Right == outermost || !MayWrap(and.Right.SkipIntoParens())); // If both may wrap, the left is cast
    }

    /// <summary>
    /// Whether VB may throw for an overflow anywhere within the expression
    /// </summary>
    public bool MayOverflowWithin(VBSyntax.ExpressionSyntax vbNode) =>
        vbNode.DescendantNodesAndSelf().OfType<VBSyntax.ExpressionSyntax>().Any(e => !_semanticModel.GetConstantValue(e).HasValue && (
            e is VBSyntax.LambdaExpressionSyntax || // Its statements may overflow too
            e.IsKind(VBasic.SyntaxKind.AddExpression, VBasic.SyntaxKind.SubtractExpression, VBasic.SyntaxKind.MultiplyExpression, VBasic.SyntaxKind.UnaryMinusExpression) ||
            IsNarrowingNumeric(VBasic.VisualBasicExtensions.GetConversion(_semanticModel, e)) ||
            _semanticModel.GetOperation(e) is IConversionOperation conversion && IsNarrowingNumeric(VBasic.VisualBasicExtensions.GetConversion(conversion))));

    private static bool IsNarrowingNumeric(VBasic.Conversion conversion) => conversion.IsNarrowing && (conversion.IsNumeric || conversion.IsNullableValueType);

    /// <summary>
    /// The VB type of an intrinsic operator on a small integer type, which C# promotes to int, or null for any other expression
    /// </summary>
    public ITypeSymbol GetPromotedTypeOrNull(VBSyntax.ExpressionSyntax vbNode)
    {
        var node = vbNode.SkipIntoParens();
        if (!node.IsKind(PromotingOperatorKinds) || IsUserDefinedOperator(node)) return null;
        var type = _semanticModel.GetTypeInfo(node).Type;
        return IsSmallIntegerType(GetUnderlyingType(type)) ? type : null;
    }

    /// <summary>
    /// VB masks a shift count to the bits of the shifted type (e.g. 7 for Byte), C# masks it to the bits of the promoted int (31).
    /// Larger types match, so need no mask.
    /// </summary>
    /// <remarks>https://learn.microsoft.com/dotnet/visual-basic/language-reference/operators/left-shift-operator</remarks>
    /// <param name="shiftedType">The type of the shift, or of its left operand: an enum is shifted as its underlying type (with Option Strict Off)</param>
    public static int? GetShiftCountMaskOrNull(ITypeSymbol shiftedType) =>
        GetUnderlyingNumericType(shiftedType)?.SpecialType switch {
            SpecialType.System_Byte or SpecialType.System_SByte => 7,
            SpecialType.System_Int16 or SpecialType.System_UInt16 => 15,
            _ => null
        };

    /// <summary>
    /// The type the value is converted to by its consumer, unless that's the VB type itself
    /// </summary>
    /// <remarks>For an explicit conversion (e.g. CInt), the operand's own converted type is just its type</remarks>
    public ITypeSymbol GetCSharpTypeOrNull(VBSyntax.ExpressionSyntax vbNode, ITypeSymbol targetType)
    {
        if (GetPromotedTypeOrNull(vbNode) is not { } vbType || NeedsCastToVbType(vbNode) || !IsConversionToAnotherType(targetType, vbType)) {
            return null;
        }
        return GetInt32Like(vbType);
    }

    /// <summary>
    /// The type VB shifts a left operand of <paramref name="leftType"/> as, which is also the shift's result type: an integral type stays as it is.
    /// With Option Strict Off, an enum is shifted as its underlying type, Boolean as Short, and a fractional type or String as Long. C# can shift none of those.
    /// </summary>
    /// <remarks>https://learn.microsoft.com/dotnet/visual-basic/language-reference/operators/left-shift-operator</remarks>
    public ITypeSymbol GetVbShiftedType(ITypeSymbol leftType)
    {
        var compilation = _semanticModel.Compilation;
        var underlying = GetUnderlyingType(leftType);
        var shifted = underlying switch {
            INamedTypeSymbol { EnumUnderlyingType: { } enumUnderlyingType } => enumUnderlyingType,
            { SpecialType: SpecialType.System_Boolean } => compilation.GetSpecialType(SpecialType.System_Int16),
            { SpecialType: SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal or SpecialType.System_String } =>
                compilation.GetSpecialType(SpecialType.System_Int64),
            _ => underlying
        };
        return leftType.IsNullable() ? compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(shifted) : shifted;
    }

    /// <summary>
    /// The type C# gives an intrinsic operator whose VB result type is <paramref name="vbResultType"/>
    /// </summary>
    public ITypeSymbol GetCSharpOperatorResultType(ITypeSymbol vbResultType) =>
        IsSmallIntegerType(GetUnderlyingType(vbResultType)) ? GetInt32Like(vbResultType) : vbResultType;

    private ITypeSymbol GetInt32Like(ITypeSymbol vbType)
    {
        var int32 = _semanticModel.Compilation.GetSpecialType(SpecialType.System_Int32);
        return vbType.IsNullable() ? _semanticModel.Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(int32) : int32;
    }

    private bool AcceptsPromotedValue(VBSyntax.ExpressionSyntax outermost, ITypeSymbol vbType)
    {
        var convertedType = GetTargetType(outermost);
        var targetType = GetUnderlyingType(convertedType);
        var underlyingVbType = GetUnderlyingType(vbType);
        // C#'s ?? converts neither operand to the If's type, so the int stays an int, unless that's a wider type
        var isCoalesced = IsCoalescedOperand(outermost);
        var isConversionToAnotherType = isCoalesced
            ? !SymbolEqualityComparer.Default.Equals(targetType, underlyingVbType)
            : IsConversionToAnotherType(convertedType, vbType);
        if (targetType?.SpecialType is SpecialType.System_String or SpecialType.System_Boolean) return true;
        // Without a format string, an in-range int formats like the VB type (whereas e.g. :X formats a negative int with 32 bits)
        if (outermost.Parent is VBSyntax.InterpolationSyntax { FormatClause: null }) return true;
        // Each case compares with the value, which an in-range int has just the same
        if (outermost.Parent is VBSyntax.SelectStatementSyntax) return true;
        if (IsIntrinsicOperator(outermost.Parent)) return targetType.IsNumericType();
        return GetUnderlyingNumericType(targetType).IsNumericType() && isConversionToAnotherType;
    }

    /// <summary>
    /// Whether converting to <paramref name="targetType"/> produces a value of another C# type (so the int can be converted instead), rather than just wrapping it in Nullable
    /// </summary>
    private static bool IsConversionToAnotherType(ITypeSymbol targetType, ITypeSymbol vbType) =>
        !SymbolEqualityComparer.Default.Equals(GetUnderlyingType(targetType), GetUnderlyingType(vbType)) || vbType.IsNullable() && !targetType.IsNullable();

    private ITypeSymbol GetTargetType(VBSyntax.ExpressionSyntax outermost) => outermost.Parent switch {
        VBSyntax.CastExpressionSyntax or VBSyntax.PredefinedCastExpressionSyntax => _semanticModel.GetTypeInfo(outermost.Parent).Type,
        // The value of a nullable first operand is converted to the type of If, rather than to its own converted type
        VBSyntax.BinaryConditionalExpressionSyntax coalesce when IsCoalescedOperand(outermost) => _semanticModel.GetTypeInfo(coalesce).Type,
        _ => _semanticModel.GetTypeInfo(outermost).ConvertedType
    };

    private static bool IsCoalescedOperand(VBSyntax.ExpressionSyntax outermost) =>
        outermost.Parent is VBSyntax.BinaryConditionalExpressionSyntax coalesce && coalesce.FirstExpression == outermost;

    /// <summary>
    /// Whether the C# value of the promoted operator always equals the VB value. Its operands' values do, since any that may not is cast.
    /// </summary>
    private bool IsResultInRange(VBSyntax.ExpressionSyntax node)
    {
        var isSigned = IsSigned(_semanticModel.GetTypeInfo(node).Type);
        // VB rejects any other constant that's out of range
        var isConstant = _semanticModel.GetConstantValue(node).HasValue;
        return VBasic.VisualBasicExtensions.Kind(node) switch {
            VBasic.SyntaxKind.AndExpression or VBasic.SyntaxKind.OrExpression or VBasic.SyntaxKind.ExclusiveOrExpression or VBasic.SyntaxKind.ModuloExpression or
                VBasic.SyntaxKind.RightShiftExpression or VBasic.SyntaxKind.UnaryPlusExpression => true,
            // Not maps the signed range onto itself (~x == -x - 1)
            VBasic.SyntaxKind.NotExpression => isSigned,
            VBasic.SyntaxKind.LeftShiftExpression => isConstant ? IsConstantShiftExact((VBSyntax.BinaryExpressionSyntax)node) : IsByteShiftedWithinUShort((VBSyntax.BinaryExpressionSyntax)node),
            // The most negative value divided by -1 is out of range
            VBasic.SyntaxKind.IntegerDivideExpression => isConstant || !isSigned,
            // VB negates an operand of another type (e.g. Byte or Boolean) in the result type, which is wide enough for every negated value
            VBasic.SyntaxKind.UnaryMinusExpression => isConstant || !IsSameUnderlyingType(node, ((VBSyntax.UnaryExpressionSyntax)node).Operand),
            _ => isConstant
        };
    }

    /// <summary>
    /// C# shifts the exact left operand by the masked count without wrapping, see <see cref="GetShiftCountMaskOrNull"/>
    /// </summary>
    private bool IsConstantShiftExact(VBSyntax.BinaryExpressionSyntax shift)
    {
        var mask = GetShiftCountMaskOrNull(_semanticModel.GetTypeInfo(shift).Type) ?? 31;
        // VB's True is -1 as a number
        var left = _semanticModel.GetConstantValue(shift.Left).Value is bool b ? (b ? -1 : 0) : Convert.ToInt64(_semanticModel.GetConstantValue(shift.Left).Value);
        var count = Convert.ToInt32(_semanticModel.GetConstantValue(shift.Right).Value) & mask;
        return left << count == Convert.ToInt64(_semanticModel.GetConstantValue(shift).Value);
    }

    /// <summary>
    /// e.g. <c>CUShort(high) &lt;&lt; 8 Or low</c>
    /// </summary>
    private bool IsByteShiftedWithinUShort(VBSyntax.BinaryExpressionSyntax shift) =>
        _semanticModel.GetTypeInfo(shift).Type.SpecialType == SpecialType.System_UInt16 &&
        shift.Left.SkipIntoParens() is VBSyntax.PredefinedCastExpressionSyntax cast && _semanticModel.GetTypeInfo(cast.Expression).Type?.SpecialType == SpecialType.System_Byte &&
        _semanticModel.GetConstantValue(shift.Right).Value is int and >= 0 and <= 8;

    private static bool IsSigned(ITypeSymbol smallType) => GetUnderlyingType(smallType).SpecialType is SpecialType.System_SByte or SpecialType.System_Int16;

    private bool IsSameUnderlyingType(VBSyntax.ExpressionSyntax a, VBSyntax.ExpressionSyntax b) =>
        GetUnderlyingType(_semanticModel.GetTypeInfo(a).Type)?.SpecialType == GetUnderlyingType(_semanticModel.GetTypeInfo(b).Type)?.SpecialType;

    private bool IsIntrinsicOperator(SyntaxNode node) =>
        node is VBSyntax.BinaryExpressionSyntax or VBSyntax.UnaryExpressionSyntax && !node.IsKind(VBasic.SyntaxKind.AddressOfExpression) && !IsUserDefinedOperator(node);

    private bool IsUserDefinedOperator(SyntaxNode node) =>
        _semanticModel.GetSymbolInfo(node).Symbol is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator };

    private static ITypeSymbol GetUnderlyingType(ITypeSymbol type) => type?.GetNullableUnderlyingType() ?? type;

    public static ITypeSymbol GetUnderlyingNumericType(ITypeSymbol type) =>
        GetUnderlyingType(type) is INamedTypeSymbol { EnumUnderlyingType: { } enumUnderlyingType } ? enumUnderlyingType : GetUnderlyingType(type);

    private static bool IsSmallIntegerType(ITypeSymbol type) =>
        type?.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16;
}
