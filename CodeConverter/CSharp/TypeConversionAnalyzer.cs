using System.Globalization;
using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Operations;
using CastExpressionSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.CastExpressionSyntax;
using Conversion = Microsoft.CodeAnalysis.VisualBasic.Conversion;
using ExpressionSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionSyntax;
using IdentifierNameSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax;
using InvocationExpressionSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax;
using MemberAccessExpressionSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax;
using SyntaxFactory = Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using SyntaxKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;
using TypeSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.TypeSyntax;

namespace ICSharpCode.CodeConverter.CSharp;

/// <remarks>See https://docs.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/conversions </remarks>
internal class TypeConversionAnalyzer
{
    private readonly CSharpCompilation _csCompilation;
    private readonly SemanticModel _semanticModel;
    private readonly HashSet<string> _extraUsingDirectives;
    private readonly SyntaxGenerator _csSyntaxGenerator;
    private readonly ExpressionEvaluator _expressionEvaluator;
    private readonly VisualBasicNullableExpressionsConverter _vbNullableExpressionsConverter;

    public VisualBasicNullableExpressionsConverter NullableExpressionsConverter => _vbNullableExpressionsConverter;

    private readonly SmallIntegerOperatorPromotion _smallIntegerOperatorPromotion;

    public TypeConversionAnalyzer(SemanticModel semanticModel, CSharpCompilation csCompilation,
        HashSet<string> extraUsingDirectives, SyntaxGenerator csSyntaxGenerator, ExpressionEvaluator expressionEvaluator, 
        VisualBasicNullableExpressionsConverter vbNullableExpressionsConverter)
    {
        _semanticModel = semanticModel;
        _csCompilation = csCompilation;
        _extraUsingDirectives = extraUsingDirectives;
        _csSyntaxGenerator = csSyntaxGenerator;
        _expressionEvaluator = expressionEvaluator;
        _vbNullableExpressionsConverter = vbNullableExpressionsConverter;
        _smallIntegerOperatorPromotion = new SmallIntegerOperatorPromotion(semanticModel);
    }

    /// <inheritdoc cref="SmallIntegerOperatorPromotion"/>
    public ExpressionSyntax CastPromotedOperatorResultIfNeeded(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode)
    {
        if (!_smallIntegerOperatorPromotion.NeedsCastToVbType(vbNode)) return csNode;
        var vbType = _smallIntegerOperatorPromotion.GetPromotedTypeOrNull(vbNode);
        return _smallIntegerOperatorPromotion.MayWrap(vbNode) ? CreateWrappingCast(csNode, vbType, vbNode) : CreateCast(csNode, vbType);
    }

    /// <summary>
    /// Casts an int to a small integer type without throwing, even though the output is checked for overflow
    /// </summary>
    /// <remarks>
    /// An unchecked context would also hide an overflow within the operands, which VB throws for (unless the build configuration removes the checks).
    /// So where there may be one, the bits that don't fit are dropped before casting instead.
    /// </remarks>
    /// <param name="vbOperands">The expression the operands are in</param>
    public ExpressionSyntax CreateWrappingCast(ExpressionSyntax csInt, ITypeSymbol smallType, VBSyntax.ExpressionSyntax vbOperands)
    {
        if (!_smallIntegerOperatorPromotion.MayOverflowWithin(vbOperands)) {
            return SyntaxFactory.CheckedExpression(SyntaxKind.UncheckedExpression, CreateCast(csInt, smallType));
        }
        var bits = SmallIntegerOperatorPromotion.GetShiftCountMaskOrNull(smallType).Value + 1;
        var isSigned = SmallIntegerOperatorPromotion.GetUnderlyingNumericType(smallType).SpecialType is SpecialType.System_SByte or SpecialType.System_Int16;
        ExpressionSyntax Apply(SyntaxKind kind, ExpressionSyntax left, int right) =>
            SyntaxFactory.BinaryExpression(kind, left.AddParens(), LiteralConversions.GetLiteralExpression(right));
        var inRange = isSigned
            ? Apply(SyntaxKind.RightShiftExpression, Apply(SyntaxKind.LeftShiftExpression, csInt, 32 - bits), 32 - bits)
            : Apply(SyntaxKind.BitwiseAndExpression, csInt, (1 << bits) - 1);
        return CreateCast(inRange.AddParens(), smallType);
    }

    /// <inheritdoc cref="SmallIntegerOperatorPromotion.GetVbShiftedType"/>
    public ITypeSymbol GetVbShiftedType(ITypeSymbol leftType) => _smallIntegerOperatorPromotion.GetVbShiftedType(leftType);

    /// <inheritdoc cref="SmallIntegerOperatorPromotion.GetCSharpOperatorResultType"/>
    public ITypeSymbol GetCSharpOperatorResultType(ITypeSymbol vbResultType) => _smallIntegerOperatorPromotion.GetCSharpOperatorResultType(vbResultType);

    /// <inheritdoc cref="SmallIntegerOperatorPromotion.GetShiftCountMaskOrNull"/>
    /// <remarks>
    /// A constant count out of range is replaced by its masked value, which is what VB shifts by, so a named constant loses its name there; one in range keeps it.
    /// </remarks>
    public ExpressionSyntax MaskShiftCountIfNeeded(ITypeSymbol shiftedType, VBSyntax.ExpressionSyntax vbCount, ExpressionSyntax csCount)
    {
        if (SmallIntegerOperatorPromotion.GetShiftCountMaskOrNull(shiftedType) is not { } mask) return csCount;
        if (GetIntegralConstantOrNull(vbCount) is { } count) {
            return count is >= 0 && count <= mask ? csCount : LiteralConversions.GetLiteralExpression((int)(count & mask));
        }
        if (vbCount.SkipIntoParens() is VBSyntax.BinaryExpressionSyntax { RawKind: (int)VBasic.SyntaxKind.AndExpression } and &&
            (GetIntegralConstantOrNull(and.Left) ?? GetIntegralConstantOrNull(and.Right)) is >= 0 and var andMask && andMask <= mask) {
            return csCount;
        }
        return SyntaxFactory.BinaryExpression(SyntaxKind.BitwiseAndExpression, csCount.AddParens(), LiteralConversions.GetLiteralExpression(mask)).AddParens();
    }

    /// <remarks>A fractional constant is the integer VB converts it to, rounding to even</remarks>
    private long? GetIntegralConstantOrNull(VBSyntax.ExpressionSyntax vbNode) =>
        _semanticModel.GetConstantValue(vbNode) switch {
            { HasValue: true, Value: sbyte or byte or short or ushort or int or uint or long } constant => Convert.ToInt64(constant.Value, CultureInfo.InvariantCulture),
            { HasValue: true, Value: decimal m } => (long)Math.Round(m),
            { HasValue: true, Value: double or float } constant => (long)Math.Round(Convert.ToDouble(constant.Value, CultureInfo.InvariantCulture)),
            _ => null
        };

    /// <inheritdoc cref="DeclaredConstantConverter"/>
    public ExpressionSyntax ConvertDeclaredConstant(VBSyntax.ExpressionSyntax vbValue, ExpressionSyntax csValue, ITypeSymbol targetType, bool requiresExactType = false, IParameterSymbol parameter = null) =>
        new DeclaredConstantConverter(_semanticModel, _csCompilation, GetTypeSyntax).Convert(vbValue, csValue, targetType, requiresExactType, parameter);

    /// <summary>
    /// VB's &amp; converts a Nullable operand to a string as its boxed value: Nothing is empty, a Date is in VB's format and an enum is its number,
    /// whereas C#'s + gives an enum's name and a DateTime's own format. Other types' strings are the same, but a left operand is converted to String explicitly,
    /// which would take its value and throw for Nothing.
    /// </summary>
    /// <returns>Null where C#'s string concatenation gives the same</returns>
    public ExpressionSyntax ConvertConcatenatedNullableOrNull(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, bool isLeftOperand = false)
    {
        if (_semanticModel.GetTypeInfo(vbNode).Type?.GetNullableUnderlyingType() is not { } valueType || !isLeftOperand && !valueType.IsEnumType() && !valueType.IsDateType()) return null;
        var objectType = _semanticModel.Compilation.GetSpecialType(SpecialType.System_Object);
        var boxed = ValidSyntaxFactory.CastExpression(GetTypeSyntax(objectType), csNode.AddParens());
        return AddExplicitConversion(vbNode, boxed, forceSourceType: objectType, forceTargetType: _semanticModel.Compilation.GetSpecialType(SpecialType.System_String));
    }

    /// <summary>
    /// A constant Nothing typed as Object is Nothing, e.g. DirectCast(Nothing, Object), so converted to a structure it's the default value rather than a null that can't be unboxed.
    /// VB may convert it through a structure, e.g. a Date for Date &amp; Nothing, which then gives that default's string rather than an empty one.
    /// Where a Conversions method converts a named constant directly, that gives the default too, and keeps the constant's name.
    /// A String Nothing isn't converted this way: VB converts it as a string, which throws for e.g. a Boolean or a Date.
    /// </summary>
    private ExpressionSyntax ConvertNothingConstantOrNull(VBSyntax.ExpressionSyntax vbNode, ITypeSymbol forceTargetType)
    {
        if (vbNode == null || vbNode.SkipIntoParens().IsKind(VBasic.SyntaxKind.NothingLiteralExpression)
            || _semanticModel.GetConstantValue(vbNode) is not { HasValue: true, Value: null }) return null;
        var typeInfo = _semanticModel.GetTypeInfo(vbNode);
        if (typeInfo.Type is { SpecialType: not SpecialType.System_Object }) return null;
        var targetType = forceTargetType ?? typeInfo.ConvertedType;
        var operation = _semanticModel.GetOperation(vbNode);
        var structureType = (operation?.Parent as IConversionOperation)?.Type is { IsValueType: true } converted && !converted.IsNullable()
            ? converted
            : targetType is { IsValueType: true } && !targetType.IsNullable() ? targetType : null;
        if (structureType == null) return null;
        var isDirect = SymbolEqualityComparer.Default.Equals(structureType, targetType);
        // A named constant keeps its name, which a Conversions method converts to the default too
        if (isDirect && vbNode.SkipIntoParens() is VBSyntax.IdentifierNameSyntax or VBSyntax.MemberAccessExpressionSyntax
            && ExpressionEvaluator.ConversionsTypeFullNames.ContainsKey(structureType.GetFullMetadataName())) return null;
        var defaultValue = SyntaxFactory.DefaultExpression(GetTypeSyntax(structureType));
        return isDirect ? defaultValue
            : AddExplicitConversion(vbNode, defaultValue, forceSourceType: structureType, forceTargetType: targetType);
    }

    /// <summary>
    /// VB's ^ converts both operands to Double, and is lifted to Double? over a Nullable operand: Nothing if either operand is, where a cast of it to Double would throw
    /// </summary>
    /// <param name="liftedResultType">A Nullable type to convert a lifted result to (e.g. a compound assignment's left side), so the conversion is lifted along with the operator</param>
    private static ExpressionSyntax DefaultNullableDouble() =>
        SyntaxFactory.DefaultExpression(SyntaxFactory.NullableType(SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.DoubleKeyword))));

    public ExpressionSyntax ConvertToPow(VBSyntax.ExpressionSyntax vbLeft, ExpressionSyntax csLeft, VBSyntax.ExpressionSyntax vbRight, ExpressionSyntax csRight, ITypeSymbol liftedResultType = null)
    {
        var doubleType = _semanticModel.Compilation.GetSpecialType(SpecialType.System_Double);
        var leftType = _semanticModel.GetTypeInfo(vbLeft).Type;
        var rightType = _semanticModel.GetTypeInfo(vbRight).Type;
        // A constant Nothing VB lifts for makes the result Nothing, so it's a typed Double? null, which can be matched where a bare null or default can't
        var nullableDoubleType = _semanticModel.Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(doubleType);
        if (_vbNullableExpressionsConverter.IsNothingConvertedToNullable(vbLeft)) (csLeft, leftType) = (DefaultNullableDouble(), nullableDoubleType);
        if (_vbNullableExpressionsConverter.IsNothingConvertedToNullable(vbRight)) (csRight, rightType) = (DefaultNullableDouble(), nullableDoubleType);
        // The value of a Nullable operand has its underlying type
        // An operand's value bound by a pattern isn't what the VB node converts to, so has its type forced too
        ExpressionSyntax ToDouble(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax original, ITypeSymbol type, ExpressionSyntax value) =>
            AddExplicitConversion(vbNode, value, forceSourceType: type.GetNullableUnderlyingType() ?? (value == original ? null : type), forceTargetType: doubleType);
        ExpressionSyntax Pow(ExpressionSyntax left, ExpressionSyntax right) =>
            new KnownMethod(nameof(System), nameof(Math), nameof(Math.Pow)).Invoke(_extraUsingDirectives, ToDouble(vbLeft, csLeft, leftType, left), ToDouble(vbRight, csRight, rightType, right));

        if (liftedResultType?.GetNullableUnderlyingType() is { } resultValueType) {
            return _vbNullableExpressionsConverter.LiftOrNull(vbLeft, csLeft, vbRight, csRight,
                (left, right) => AddExplicitConversion(vbLeft, Pow(left, right), forceSourceType: doubleType, forceTargetType: resultValueType), GetTypeSyntax(liftedResultType)) ?? Pow(csLeft, csRight);
        }
        var nullableDouble = SyntaxFactory.NullableType(SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.DoubleKeyword)));
        return _vbNullableExpressionsConverter.LiftOrNull(vbLeft, csLeft, vbRight, csRight, Pow, nullableDouble) ?? Pow(csLeft, csRight);
    }

    public ExpressionSyntax AddExplicitConversion(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, bool addParenthesisIfNeeded = true, bool defaultToCast = false, bool isConst = false, ITypeSymbol forceSourceType = null, ITypeSymbol forceTargetType = null)
    {
        if (csNode == null) return null;
        if (forceSourceType == null && ConvertNothingConstantOrNull(vbNode, forceTargetType) is { } nothing) return nothing;

        var conversionKind = AnalyzeConversion(vbNode, defaultToCast, isConst, forceSourceType, forceTargetType);
        csNode = addParenthesisIfNeeded && conversionKind is TypeConversionKind.DestructiveCast or TypeConversionKind.NonDestructiveCast
            ? vbNode.ParenthesizeIfPrecedenceCouldChange(csNode)
            : csNode;
        return AddExplicitConversion(vbNode, csNode, conversionKind, addParenthesisIfNeeded, isConst, forceSourceType: forceSourceType, forceTargetType: forceTargetType).Expr;
    }

    public (ExpressionSyntax Expr, bool IsConst) AddExplicitConversion(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, TypeConversionKind conversionKind, bool addParenthesisIfNeeded = false, bool requiresConst = false, ITypeSymbol forceSourceType = null, ITypeSymbol forceTargetType = null)
    {
        var (vbType, vbConvertedType) = GetTypeInfo(vbNode, forceSourceType, forceTargetType);
        bool resultConst = false;

        if (requiresConst) {
            var (constExpression, isCorrectType) = _expressionEvaluator.GetConstantOrNull(vbNode, vbConvertedType, conversionKind, csNode);
            if (isCorrectType) {
                return (constExpression, true);
            }
            if (constExpression != null) {
                csNode = constExpression ?? csNode;
                resultConst = true;
            }
        }

        var typeConvertedResult = AddTypeConversion(vbNode, csNode, conversionKind, addParenthesisIfNeeded, vbType, vbConvertedType);
        return (typeConvertedResult, resultConst);
    }

    private ExpressionSyntax AddTypeConversion(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, TypeConversionKind conversionKind, bool addParenthesisIfNeeded, ITypeSymbol vbType, ITypeSymbol vbConvertedType)
    {
        switch (conversionKind) {
            case TypeConversionKind.FractionalNumberRoundThenCast:
                if (GetRoundedConstantOrNull(vbNode, csNode, vbConvertedType) is { } roundedConstant) return roundedConstant;
                var roundMethod = GetRoundMethod(vbNode, vbConvertedType);
                if (vbType.IsNullable() && vbConvertedType.IsNullable()) {
                    return _vbNullableExpressionsConverter.InvokeConversionWhenNotNull(vbNode, csNode, roundMethod, GetTypeSyntax(vbConvertedType));
                }
                csNode = SyntaxFactory.InvocationExpression(roundMethod, ExpressionSyntaxExtensions.CreateArgList(vbType.IsNullable() ? csNode.NullableGetValueExpression() : csNode));
                return AddTypeConversion(vbNode, csNode, TypeConversionKind.NonDestructiveCast, addParenthesisIfNeeded, vbType, vbConvertedType);
            case TypeConversionKind.EnumConversionThenCast:
                vbConvertedType.IsNullable(out var convertedNullableType);
                var underlyingEnumType = ((INamedTypeSymbol)(convertedNullableType ?? vbConvertedType)).EnumUnderlyingType;
                csNode = vbType.IsNullable() && convertedNullableType != null
                    ? _vbNullableExpressionsConverter.InvokeConversionWhenNotNull(vbNode, csNode, GetConversionsMemberAccess(underlyingEnumType), GetTypeSyntax(vbConvertedType))
                    : AddTypeConversion(vbNode, csNode, TypeConversionKind.Conversion, addParenthesisIfNeeded, vbType, underlyingEnumType);

                return AddTypeConversion(vbNode, csNode, TypeConversionKind.NonDestructiveCast, addParenthesisIfNeeded, vbType, vbConvertedType);
            case TypeConversionKind.EnumCastThenConversion:
                var enumUnderlyingType = ((INamedTypeSymbol) vbType).EnumUnderlyingType;
                csNode = AddTypeConversion(vbNode, csNode, TypeConversionKind.NonDestructiveCast, addParenthesisIfNeeded, vbType, enumUnderlyingType);
                return AddTypeConversion(vbNode, csNode, TypeConversionKind.Conversion, addParenthesisIfNeeded, enumUnderlyingType, vbConvertedType);
            case TypeConversionKind.UserDefinedConversion:
                var conversionOperator = ClassifyVbConversion(vbType, vbConvertedType).MethodSymbol;
                var operand = AddExplicitConversion(vbNode, csNode, forceSourceType: vbType, forceTargetType: conversionOperator.Parameters.Single().Type);
                var result = CreateCast(operand, conversionOperator.ReturnType);
                return AddExplicitConversion(vbNode, result, forceSourceType: conversionOperator.ReturnType, forceTargetType: vbConvertedType);
            case TypeConversionKind.LiteralSuffix:
                if (csNode is CSSyntax.LiteralExpressionSyntax && vbNode is VBSyntax.LiteralExpressionSyntax { Token: { Value: { } val, Text: { } text } } && LiteralConversions.GetLiteralExpression(val, text, vbConvertedType) is { } csLiteral) {
                    return csLiteral;
                }
                // A negative hex or binary literal has a type of its own rather than a suffix, e.g. unchecked((int)0xFFFFFFFF)
                return csNode is CSSyntax.CheckedExpressionSyntax ? CreateCast(csNode, vbConvertedType) : csNode;
            case TypeConversionKind.Unknown:
            case TypeConversionKind.Identity:
                return addParenthesisIfNeeded ? vbNode.ParenthesizeIfPrecedenceCouldChange(csNode) : csNode;
            case TypeConversionKind.DestructiveCast:
            case TypeConversionKind.NonDestructiveCast:
                return CreateCastOrConditionCast(vbNode, csNode, vbType, vbConvertedType);
            case TypeConversionKind.Conversion:
                return AddExplicitConvertTo(vbNode, csNode, vbType, vbConvertedType);
            case TypeConversionKind.NullableBool:
                return csNode.EqualsTrue();
            case TypeConversionKind.StringToCharArray:
                var memberAccessExpressionSyntax = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, csNode.AddParensUnlessPrimary(), ValidSyntaxFactory.IdentifierName(nameof(string.ToCharArray)));
                return SyntaxFactory.InvocationExpression(memberAccessExpressionSyntax,
                    SyntaxFactory.ArgumentList());
            case TypeConversionKind.DelegateConstructor:
                return SyntaxFactory.ObjectCreationExpression(GetCommonDelegateTypeOrNull(vbNode, vbConvertedType)).WithArgumentList(new[]{csNode}.CreateCsArgList());
            default:
                throw new ArgumentOutOfRangeException(nameof(conversionKind), conversionKind, null);
        }
    }

    /// <summary>
    /// VB converts a fractional constant at compile time, rounding to even, so the result is still a constant (e.g. for a Const or a Case), whereas a call isn't.
    /// Only a literal or a named constant is folded, so a calculation stays visible.
    /// A caller may convert a larger C# expression than <paramref name="vbNode"/> (e.g. the whole of a compound assignment), which mustn't be replaced by its constant.
    /// </summary>
    private ExpressionSyntax GetRoundedConstantOrNull(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, ITypeSymbol vbConvertedType)
    {
        var csValue = csNode.SkipIntoParens() is CSSyntax.PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression } csNegation ? csNegation.Operand.SkipIntoParens() : csNode.SkipIntoParens();
        if (csValue is not (CSSyntax.LiteralExpressionSyntax or IdentifierNameSyntax or MemberAccessExpressionSyntax)) return null;
        var node = vbNode.SkipIntoParens();
        if (node is VBSyntax.UnaryExpressionSyntax { RawKind: (int)VBasic.SyntaxKind.UnaryMinusExpression } negation) node = negation.Operand.SkipIntoParens();
        if (node is not (VBSyntax.LiteralExpressionSyntax or VBSyntax.IdentifierNameSyntax or VBSyntax.MemberAccessExpressionSyntax)) return null;
        if (_semanticModel.GetConstantValue(vbNode) is not { HasValue: true, Value: double or float or decimal } constant) return null;
        var targetType = vbConvertedType.GetNullableUnderlyingType() ?? vbConvertedType;
        var rounded = constant.Value is decimal m ? Math.Round(m) : (object)Math.Round(Convert.ToDouble(constant.Value, CultureInfo.InvariantCulture));
        var value = targetType.SpecialType switch {
            SpecialType.System_Byte => Convert.ToByte(rounded, CultureInfo.InvariantCulture),
            SpecialType.System_SByte => Convert.ToSByte(rounded, CultureInfo.InvariantCulture),
            SpecialType.System_Int16 => Convert.ToInt16(rounded, CultureInfo.InvariantCulture),
            SpecialType.System_UInt16 => Convert.ToUInt16(rounded, CultureInfo.InvariantCulture),
            SpecialType.System_Int32 => Convert.ToInt32(rounded, CultureInfo.InvariantCulture),
            SpecialType.System_UInt32 => Convert.ToUInt32(rounded, CultureInfo.InvariantCulture),
            SpecialType.System_Int64 => Convert.ToInt64(rounded, CultureInfo.InvariantCulture),
            SpecialType.System_UInt64 => (object)Convert.ToUInt64(rounded, CultureInfo.InvariantCulture),
            _ => null
        };
        return value == null ? null : LiteralConversions.GetLiteralExpression(value, convertedType: targetType);
    }

    private TypeSyntax GetTypeSyntax(ITypeSymbol type) => (TypeSyntax)_csSyntaxGenerator.TypeExpression(type);

    private ExpressionSyntax CreateCast(ExpressionSyntax csNode, ITypeSymbol vbConvertedType)
    {
        var typeName = GetTypeSyntax(vbConvertedType);
        if (csNode.SkipIntoParens().IsKind(SyntaxKind.DefaultLiteralExpression)) {
            return SyntaxFactory.DefaultExpression(typeName);
        }
        if (csNode.SkipIntoParens() is CastExpressionSyntax cast && cast.Type.IsEquivalentTo(typeName)) {
            return csNode;
        }

        return ValidSyntaxFactory.CastExpression(typeName, csNode);
    }

    public TypeConversionKind AnalyzeConversion(VBSyntax.ExpressionSyntax vbNode, bool alwaysExplicit = false, bool isConst = false, ITypeSymbol forceSourceType = null, ITypeSymbol forceTargetType = null)
    {
        var (vbType, vbConvertedType) = GetTypeInfo(vbNode, forceSourceType, forceTargetType);

        if (vbConvertedType is null)
        {
            return TypeConversionKind.Unknown;
        }
        if (forceSourceType == null && vbNode.SkipIntoParens().IsKind(Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.NothingLiteralExpression)) return TypeConversionKind.NonDestructiveCast;

        if (vbType is null) {
            return GetCommonDelegateTypeOrNull(vbNode, vbConvertedType) is {} ? TypeConversionKind.DelegateConstructor : TypeConversionKind.Unknown;
        }

        var vbConversion = ClassifyVbConversion(vbType, vbConvertedType);
        if (vbConversion.MethodSymbol is { } conversionOperator && !vbType.IsNullable()) { // Otherwise VB may lift the conversion, giving Nothing for Nothing
            return IsStandardConversionInCSharp(vbType, conversionOperator.Parameters.Single().Type) && IsStandardConversionInCSharp(conversionOperator.ReturnType, vbConvertedType)
                ? AnalyzeVbConversion(alwaysExplicit, vbType, vbConvertedType, vbConversion)
                : TypeConversionKind.UserDefinedConversion;
        }

        if (vbType.IsEnumType()) {
            if (vbConvertedType.IsNumericType()) {
                return TypeConversionKind.NonDestructiveCast;
            }

            if (vbType.Equals(vbConvertedType, SymbolEqualityComparer.IncludeNullability) ||
                (vbConvertedType.IsNullable() && vbType.Equals(vbConvertedType.GetNullableUnderlyingType(), SymbolEqualityComparer.IncludeNullability)) ||
                vbConvertedType.SpecialType == SpecialType.System_Object) {
                return TypeConversionKind.Identity;
            }

            if (vbConvertedType.SpecialType == SpecialType.System_String) {
                return TypeConversionKind.EnumCastThenConversion;
            }
            return TypeConversionKind.Conversion;
        }

        vbType.IsNullable(out var underlyingType);
        var nullableVbType = underlyingType ?? vbType;
        if (vbConvertedType.IsEnumType() && !(nullableVbType.IsIntegralOrEnumType() || nullableVbType.IsFractionalNumericType())) {
            return TypeConversionKind.EnumConversionThenCast;
        }

        var csType = GetCSType(vbType, vbNode);
        var csConvertedType = GetCSType(vbConvertedType);

        if (csType != null && csConvertedType != null &&
            TryAnalyzeCsConversion(vbNode, csType, csConvertedType, vbConversion, vbConvertedType, vbType, isConst, forceSourceType != null, out TypeConversionKind analyzeConversion)) {
            return analyzeConversion;
        }

        return AnalyzeVbConversion(alwaysExplicit, vbType, vbConvertedType, vbConversion);
    }

    private Conversion ClassifyVbConversion(ITypeSymbol from, ITypeSymbol to) => ((VBasic.VisualBasicCompilation)_semanticModel.Compilation).ClassifyConversion(from, to);

    /// <summary>
    /// VB converts to the operand type of a user-defined CType, and from its result type, with any conversion between the types (e.g. enum to Integer, or Integer to String),
    /// whereas C# only does so with a standard conversion.
    /// </summary>
    private bool IsStandardConversionInCSharp(ITypeSymbol from, ITypeSymbol to) =>
        GetCSType(from) is { } csFrom && GetCSType(to) is { } csTo
            ? _csCompilation.ClassifyConversion(csFrom, csTo).IsImplicit
            : ClassifyVbConversion(from, to).IsWidening;

    /// <remarks>
    /// An operator C# promotes to int is still an int here unless <see cref="CastPromotedOperatorResultIfNeeded"/> cast it back
    /// </remarks>
    private (ITypeSymbol Type, ITypeSymbol ConvertedType) GetTypeInfo(VBSyntax.ExpressionSyntax vbNode,
        ITypeSymbol type = null, ITypeSymbol convertedType = null)
    {
        var typeInfo = _semanticModel.GetTypeInfo(vbNode);
        convertedType ??= typeInfo.ConvertedType;
        type ??= _smallIntegerOperatorPromotion.GetCSharpTypeOrNull(vbNode, convertedType) ?? typeInfo.Type;
        return (type, convertedType);
    }

    private CSSyntax.NameSyntax GetCommonDelegateTypeOrNull(VBSyntax.ExpressionSyntax vbNode, ITypeSymbol vbConvertedType)
    {
        var parentExceptParentheses = vbNode.Parent is VBSyntax.ExpressionSyntax parentExp ? parentExp.SkipOutOfParens() : vbNode.Parent;
        if (vbConvertedType.Name != nameof(Delegate) &&
            (parentExceptParentheses is VBSyntax.SimpleArgumentSyntax || parentExceptParentheses is VBSyntax.EqualsValueSyntax)) {
            return null;
        }

        if (vbNode.SkipIntoParens() is VBSyntax.LambdaExpressionSyntax vbLambda &&
            (vbConvertedType.TypeKind == TypeKind.Delegate || vbConvertedType.Name == nameof(Delegate) || vbConvertedType.SpecialType == SpecialType.System_Object) &&
            _semanticModel.GetSymbolInfo(vbLambda).Symbol is IMethodSymbol lambdaSymbol)
        {
            return vbConvertedType.IsDelegateReferencableByName() ? (CSSyntax.NameSyntax) GetTypeSyntax(vbConvertedType) : CreateCommonDelegateTypeSyntax(lambdaSymbol);
        }

        return null;
    }

    private CSSyntax.NameSyntax CreateCommonDelegateTypeSyntax(IMethodSymbol vbLambda)
    {
        var parameters = vbLambda.Parameters
            .Select(p => (TypeSyntax) _csSyntaxGenerator.TypeExpression(p.Type));
            
        if (vbLambda.ReturnType.IsSystemVoid()) {
            return CreateType("Action", parameters);
        }

        var typeExpression = (TypeSyntax) _csSyntaxGenerator.TypeExpression(vbLambda.ReturnType);
        return CreateType("Func", parameters.Concat(typeExpression));
    }

    private static CSSyntax.NameSyntax CreateType(string baseTypeName, IEnumerable<TypeSyntax> parameters)
    {
        var parameterList = SyntaxFactory.TypeArgumentList(SyntaxFactory.SeparatedList(parameters));
        if (!parameterList.Arguments.Any()) return ValidSyntaxFactory.IdentifierName(baseTypeName);
        return SyntaxFactory.GenericName(SyntaxFactory.Identifier(baseTypeName), parameterList);
    }

    private ITypeSymbol GetCSType(ITypeSymbol vbType, VBSyntax.ExpressionSyntax vbNode = null)
    {
        // C# does not have literals for short/ushort, so the actual type here is integer, except that a negative one (in hex or binary) is cast already
        if (vbNode is VBSyntax.LiteralExpressionSyntax { Token.Value: not (short and < 0) } literal &&
            literal.IsKind(VBasic.SyntaxKind.NumericLiteralExpression) &&
            literal.Token.Text.EndsWith("S", StringComparison.InvariantCulture)) {
            return _csCompilation.GetSpecialType(SpecialType.System_Int32);
        }

        var csType = SymbolFinder.FindSimilarSymbols(vbType, _csCompilation).FirstOrDefault() ?? _csCompilation.GetTypeByMetadataName(vbType.GetFullMetadataName());

        return csType;
    }

    private bool TryAnalyzeCsConversion(VBSyntax.ExpressionSyntax vbNode, ITypeSymbol csType,
        ITypeSymbol csConvertedType, Conversion vbConversion, ITypeSymbol vbConvertedType, ITypeSymbol vbType, bool isConst, bool sourceForced,
        out TypeConversionKind typeConversionKind)
    {
        var csConversion = _csCompilation.ClassifyConversion(csType, csConvertedType);

        vbType.IsNullable(out var underlyingVbType);
        vbConvertedType.IsNullable(out var underlyingVbConvertedType);
        underlyingVbType ??= vbType;
        underlyingVbConvertedType ??= vbConvertedType;
        var vbUnderlyingConversion = ClassifyVbConversion(underlyingVbType, underlyingVbConvertedType);

        csType.IsNullable(out var underlyingCsType);
        csConvertedType.IsNullable(out var underlyingCsConvertedType);
        underlyingCsType ??= csType;
        underlyingCsConvertedType ??= csConvertedType;
        var csUnderlyingConversion = _csCompilation.ClassifyConversion(underlyingCsType, underlyingCsConvertedType);

        bool isConvertToString =
            (vbConversion.IsString || vbConversion.IsReference && vbConversion.IsNarrowing) && vbConvertedType.SpecialType == SpecialType.System_String;
        bool isConvertFractionalToInt =
            !csConversion.IsImplicit && underlyingVbType.IsFractionalNumericType() && underlyingVbConvertedType.IsIntegralOrEnumType();

        if (!csConversion.Exists || csConversion.IsUnboxing) {
            if (!sourceForced && ConvertStringToCharLiteral(vbNode, vbConvertedType, out _)) {
                typeConversionKind =
                    TypeConversionKind.Identity; // Already handled elsewhere by other usage of method
                return true;
            }

            if (vbType.SpecialType == SpecialType.System_String && vbConvertedType.IsArrayOf(SpecialType.System_Char)) {
                typeConversionKind = TypeConversionKind.StringToCharArray;
                return true;
            }
            if (isConvertToString || vbConversion.IsNarrowing) {
                typeConversionKind = underlyingVbConvertedType.IsEnumType() && !csConversion.Exists
                    ? TypeConversionKind.EnumConversionThenCast
                    : TypeConversionKind.Conversion;
                return true;
            }
        } else if (vbConversion.IsNarrowing && vbConversion.IsNullableValueType && isConvertFractionalToInt) {
            typeConversionKind = TypeConversionKind.FractionalNumberRoundThenCast;
            return true;
        } else if (vbConversion.IsNumeric && (csConversion.IsNumeric || underlyingVbConvertedType.IsEnumType()) && isConvertFractionalToInt) {
            typeConversionKind = TypeConversionKind.FractionalNumberRoundThenCast;
            return true;
        } else if (csConversion is {IsExplicit: true, IsEnumeration: true} or {IsBoxing: true, IsImplicit: false}) {
            typeConversionKind = TypeConversionKind.NonDestructiveCast;
            return true;
        } else if (vbUnderlyingConversion.IsNumeric && csUnderlyingConversion.IsNumeric) {
            // For widening, implicit, a cast is really only needed to help resolve the overload for the operator/method used.
            // e.g. When VB "&" changes to C# "+", there are lots more overloads available that implicit casts could match.
            // e.g. sbyte * ulong uses the decimal * operator in VB. In C# it's ambiguous - see ExpressionTests.vb "TestMul".
            typeConversionKind =
                isConst && IsImplicitConstantConversion(vbNode) || csUnderlyingConversion.IsIdentity || !sourceForced && IsExactTypeNumericLiteral(vbNode, underlyingVbConvertedType) ? TypeConversionKind.LiteralSuffix :
                csUnderlyingConversion.IsImplicit || underlyingVbType.IsNumericType() ? TypeConversionKind.NonDestructiveCast
                : TypeConversionKind.Conversion;
            return true;
        } else if (isConvertToString && vbType.SpecialType == SpecialType.System_Object) {
            typeConversionKind = TypeConversionKind.Conversion;
            return true;
        } 
        else if (csConversion.IsNullable && csConvertedType.SpecialType == SpecialType.System_Boolean && vbNode.AlwaysHasBooleanTypeInCSharp()) {
            typeConversionKind = IsMadeBoolByNullableOperatorConversion(vbNode) ? TypeConversionKind.Identity : TypeConversionKind.NullableBool;
            return true;
        }
        else if (csConversion.IsExplicit) {
            typeConversionKind = TypeConversionKind.DestructiveCast;
            return true;
        }

        typeConversionKind = csConversion.IsIdentity ? TypeConversionKind.Identity : TypeConversionKind.Unknown;
        return false;
    }

    /// <summary>
    /// In a condition, the nullable operator conversions already give bool (so no conversion is needed) for operators such as comparisons, Not, AndAlso and OrElse, but not for And, Or and Xor
    /// </summary>
    private static bool IsMadeBoolByNullableOperatorConversion(VBSyntax.ExpressionSyntax vbNode)
    {
        var unparenthesized = vbNode.SkipIntoParens();
        return unparenthesized is VBSyntax.BinaryExpressionSyntax or VBSyntax.UnaryExpressionSyntax &&
               !unparenthesized.IsKind(VBasic.SyntaxKind.AndExpression, VBasic.SyntaxKind.OrExpression, VBasic.SyntaxKind.ExclusiveOrExpression);
    }

    /// <summary>
    /// Whether the expression <see cref="AddExplicitConversion(VBSyntax.ExpressionSyntax, ExpressionSyntax, bool, bool, bool, ITypeSymbol, ITypeSymbol)"/> produces
    /// has the converted type as its natural C# type, so keeps that type where nothing target-types it (e.g. an element of a tuple literal assigned to var).
    /// Conversions C# does implicitly (e.g. boxing, int to int?, lambda to delegate) are left to the target type, so don't.
    /// </summary>
    public bool KeepsConvertedTypeWithoutTargetType(VBSyntax.ExpressionSyntax vbNode)
    {
        var (vbType, vbConvertedType) = GetTypeInfo(vbNode);
        if (vbConvertedType is null) return false;
        var sourceIsConvertedType = SymbolEqualityComparer.Default.Equals(vbType, vbConvertedType);
        return AnalyzeConversion(vbNode) switch {
            TypeConversionKind.Unknown or TypeConversionKind.Identity or TypeConversionKind.DelegateConstructor => sourceIsConvertedType,
            TypeConversionKind.LiteralSuffix => IsExactTypeNumericLiteral(vbNode, vbConvertedType),
            _ => true
        };
    }

    private static bool IsExactTypeNumericLiteral(VBSyntax.ExpressionSyntax vbNode, ITypeSymbol vbConvertedType) => 
        vbNode is VBSyntax.LiteralExpressionSyntax literal &&
        LiteralConversions.ConvertLiteralNumericValueOrNull(literal.Token.Value, vbConvertedType) is {};

    private bool IsImplicitConstantConversion(VBSyntax.ExpressionSyntax vbNode)
    {
        return _semanticModel.GetOperation(vbNode).Parent is IConversionOperation co && co.IsImplicit && co.Operand.ConstantValue.HasValue;
    }

    private static TypeConversionKind AnalyzeVbConversion(bool alwaysExplicit, ITypeSymbol vbType,
        ITypeSymbol vbConvertedType, Conversion vbConversion)
    {
        if (vbType.Equals(vbConvertedType, SymbolEqualityComparer.IncludeNullability) || vbConversion.IsIdentity) {
            return TypeConversionKind.Identity;
        }

        if (vbConversion.IsNumeric && (vbType.IsEnumType() || vbConvertedType.IsEnumType())) {
            return TypeConversionKind.NonDestructiveCast;
        }

        if (vbConversion.IsNarrowing && vbConversion.IsString && vbConversion.IsKind(VbConversionKind.InvolvesEnumTypeConversions)) {
            return TypeConversionKind.EnumConversionThenCast;
        }
        if (vbConversion.IsNarrowing) {
            return vbConversion.IsTypeParameter ? TypeConversionKind.Conversion : TypeConversionKind.DestructiveCast;
        }
        if (alwaysExplicit) {
            return TypeConversionKind.NonDestructiveCast;
        }

        return TypeConversionKind.Unknown;
    }

    /// <summary>
    /// Convert rounds half to even and throws on overflow like VB, whereas casting the result of Math.Round gives an arbitrary value.
    /// The cast is kept if the project has VB's overflow checks turned off, and in an expression tree, since EF6 and EF Core's Sqlite provider can't translate Convert.
    /// </summary>
    private MemberAccessExpressionSyntax GetRoundMethod(VBSyntax.ExpressionSyntax vbNode, ITypeSymbol targetType)
    {
        _extraUsingDirectives.Add(nameof(System));
        if (!_semanticModel.Compilation.Options.CheckOverflow || _vbNullableExpressionsConverter.IsWithinExpressionTree) return (MemberAccessExpressionSyntax)ValidSyntaxFactory.MemberAccess(nameof(Math), nameof(Math.Round));
        var convertMethodName = $"To{SmallIntegerOperatorPromotion.GetUnderlyingNumericType(targetType).Name}";
        // e.g. by an implementation of IValueConverter.Convert
        var isConvertHidden = _semanticModel.LookupSymbols(vbNode.SpanStart, name: nameof(Convert)).Any(s => s.ToDisplayString() != typeof(Convert).FullName);
        return (MemberAccessExpressionSyntax)(isConvertHidden
            ? ValidSyntaxFactory.MemberAccess(nameof(System), nameof(Convert), convertMethodName)
            : ValidSyntaxFactory.MemberAccess(nameof(Convert), convertMethodName));
    }

    private MemberAccessExpressionSyntax GetConversionsMemberAccess(ITypeSymbol type)
    {
        if (!ExpressionEvaluator.ConversionsTypeFullNames.TryGetValue(type.GetFullMetadataName(), out var methodId)) {
            throw new ArgumentException($"Unable to find conversion method for type {type}", nameof(type));
        }

        return GetConversionsMemberAccess(methodId.Name);
    }

    private MemberAccessExpressionSyntax GetConversionsMemberAccess(string methodId)
    {
        _extraUsingDirectives.Add("Microsoft.VisualBasic.CompilerServices");
        return SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
            ValidSyntaxFactory.IdentifierName("Conversions"), ValidSyntaxFactory.IdentifierName(methodId));
    }

    private MemberAccessExpressionSyntax GetConversionsMemberAccessGeneric(ITypeSymbol typeParameter)
    {
        _extraUsingDirectives.Add("Microsoft.VisualBasic.CompilerServices");
        return SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
            ValidSyntaxFactory.IdentifierName("Conversions"), 
            SyntaxFactory.GenericName(SyntaxFactory.Identifier("ToGenericParameter"), 
                SyntaxFactory.TypeArgumentList(SyntaxFactory.SingletonSeparatedList<TypeSyntax>(ValidSyntaxFactory.IdentifierName(typeParameter.Name)))));
    }

    /// <summary>
    /// Converting Nothing to a non-nullable type throws in VB, except in a condition: there VB lifts the conversion to Boolean? and treats Nothing as False.
    /// The default (zero) of every type convertible to Boolean also converts to False, so GetValueOrDefault matches that with a single evaluation.
    /// </summary>
    private static ExpressionSyntax GetUnderlyingValueToConvert(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNullableNode) =>
        vbNode.AlwaysHasBooleanTypeInCSharp() ? csNullableNode.GetValueOrDefault() : csNullableNode.NullableGetValueExpression();

    private ExpressionSyntax CreateCastOrConditionCast(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, ITypeSymbol vbType, ITypeSymbol vbConvertedType)
    {
        if (!vbNode.AlwaysHasBooleanTypeInCSharp()) return CreateCast(csNode, vbConvertedType);
        if (GetNullableReturnTypeOfUserDefinedConversion(vbNode) is { } nullableBoolean) {
            var operand = vbType.IsNullable() ? csNode.NullableGetValueExpression() : csNode;
            return CreateCast(operand, nullableBoolean).EqualsTrue();
        }
        return IsNonBooleanNullable(vbType, vbConvertedType)
            ? _vbNullableExpressionsConverter.ConvertWhenNotNullElseFalse(vbNode, csNode, value => CreateCast(value, vbConvertedType))
            : CreateCast(csNode, vbConvertedType);
    }

    /// <summary>
    /// In a condition, VB doesn't lift a user-defined CType returning Boolean? (a Nothing operand throws, whereas C# would lift it to give null),
    /// but treats a Nothing result as False, like any other Boolean? condition
    /// </summary>
    private ITypeSymbol GetNullableReturnTypeOfUserDefinedConversion(VBSyntax.ExpressionSyntax vbNode) =>
        VBasic.VisualBasicExtensions.GetConversion(_semanticModel, vbNode).MethodSymbol?.ReturnType is { } returnType && returnType.IsNullable() ? returnType : null;

    /// <summary>
    /// In a condition, VB lifts any other conversion to Boolean (e.g. a user-defined CType returning Boolean), so Nothing is False rather than throwing.
    /// A Boolean? condition is excluded: the nullable Boolean logic already makes it bool.
    /// </summary>
    private static bool IsNonBooleanNullable(ITypeSymbol vbType, ITypeSymbol vbConvertedType) =>
        vbType.IsNullable(out var underlyingType) && underlyingType.SpecialType != SpecialType.System_Boolean && !vbConvertedType.IsNullable();

    private ExpressionSyntax AddExplicitConvertTo(VBSyntax.ExpressionSyntax vbNode, ExpressionSyntax csNode, ITypeSymbol currentType, ITypeSymbol targetType)
    {
        var displayType = targetType.ToMinimalDisplayString(_semanticModel, vbNode.SpanStart);
        if (csNode is InvocationExpressionSyntax invoke &&
            invoke.Expression is MemberAccessExpressionSyntax expr &&
            expr.Expression is IdentifierNameSyntax name && name.Identifier.ValueText == "Conversions" &&
            expr.Name.Identifier.ValueText == $"To{displayType}") {
            return csNode;
        }

        if (GetToStringConversionOrNull(csNode, currentType, targetType) is { } csNodeToString) {
            return csNodeToString;
        }

        currentType.IsNullable(out var nullableCurrentType);
        targetType.IsNullable(out var nullableTargetType);
        if (nullableCurrentType != null && nullableTargetType == null) {
            csNode = GetUnderlyingValueToConvert(vbNode, csNode);
        }
        var typeNameForConversionMethod = nullableTargetType ?? targetType;

        MemberAccessExpressionSyntax memberAccess;
        if (typeNameForConversionMethod.TypeKind == TypeKind.TypeParameter) {
            memberAccess = GetConversionsMemberAccessGeneric(typeNameForConversionMethod);
        }
        else if (!ExpressionEvaluator.ConversionsTypeFullNames.TryGetValue(typeNameForConversionMethod.GetFullMetadataName(), out var methodId) ||
                 nullableTargetType != null && currentType.SpecialType == SpecialType.System_Object) {
            // We don't have matching Conversions method
            // or there is a cast from Object to Nullable that doesn't require Conversions
            return CreateCast(csNode, targetType);
        } else {
            // Need to use Conversions rather than Convert to match what VB does, eg. Conversions.ToInteger(True) -> -1
            memberAccess = GetConversionsMemberAccess(methodId.Name);
        }

        if (nullableCurrentType != null && nullableTargetType != null) {
            return _vbNullableExpressionsConverter.InvokeConversionWhenNotNull(vbNode, csNode, memberAccess, GetTypeSyntax(targetType));
        }

        var arguments = SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(csNode)));
        return SyntaxFactory.InvocationExpression(memberAccess, arguments);
    }

    /// <summary>
    /// For many types, Conversions.ToString is the same as ToString.
    /// I've done some checks on numeric types, could add more here in future. Any reference types will need a conditional to avoid nullref like Conversions does
    /// </summary>
    private static ExpressionSyntax GetToStringConversionOrNull(ExpressionSyntax csNode, ITypeSymbol currentType, ITypeSymbol targetType)
    {
        if (targetType.SpecialType != SpecialType.System_String) return null;

        const string toStringMethodName = "ToString";
        if (csNode is MemberAccessExpressionSyntax maes && maes.Name.Identifier.Text == toStringMethodName) {
            return csNode;
        }

        if (currentType is {SpecialType: SpecialType.System_Char} && csNode is CSSyntax.LiteralExpressionSyntax {Token: {} t} l) {
            return LiteralConversions.GetLiteralExpression(t.Value?.ToString(), convertedType: targetType)
                .WithLeadingTrivia(csNode.GetLeadingTrivia()).WithTrailingTrivia(csNode.GetTrailingTrivia());
        }

        if (currentType.IsNumericType()) {
            var toString = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                csNode.AddParens(), ValidSyntaxFactory.IdentifierName(toStringMethodName));
            return SyntaxFactory.InvocationExpression(toString, SyntaxFactory.ArgumentList());
        }
        return null;
    }

    public enum TypeConversionKind
    {
        Unknown,
        Identity,
        DestructiveCast,
        NonDestructiveCast,
        Conversion,
        EnumConversionThenCast,
        EnumCastThenConversion,
        UserDefinedConversion,
        NullableBool,
        StringToCharArray,
        DelegateConstructor,
        FractionalNumberRoundThenCast,
        LiteralSuffix
    }

    public static bool ConvertStringToCharLiteral(VBSyntax.ExpressionSyntax node,
        ITypeSymbol convertedType,
        out char chr)
    {

        var preferChar = node.Parent is VBSyntax.PredefinedCastExpressionSyntax pces &&
                         pces.Keyword.IsKind(VBasic.SyntaxKind.CCharKeyword)
                         || convertedType?.SpecialType == SpecialType.System_Char;
        if (preferChar && node.SkipIntoParens() is VBSyntax.LiteralExpressionSyntax les &&
            les.Token.Value is string str &&
            str.Length == 1) {
            chr = str.Single();
            return true;
        }

        chr = default;
        return false;
    }

    public static SyntaxKind? GetNonCompoundOrNull(SyntaxKind kind) =>
        kind switch {
            SyntaxKind.DivideAssignmentExpression=> SyntaxKind.DivideExpression,
            SyntaxKind.MultiplyAssignmentExpression => SyntaxKind.MultiplyExpression,
            SyntaxKind.AddAssignmentExpression => SyntaxKind.AddExpression,
            SyntaxKind.SubtractAssignmentExpression=> SyntaxKind.SubtractExpression,
            SyntaxKind.ModuloAssignmentExpression=> SyntaxKind.ModuloExpression,
            SyntaxKind.LeftShiftAssignmentExpression=> SyntaxKind.LeftShiftExpression,
            SyntaxKind.RightShiftAssignmentExpression=> SyntaxKind.RightShiftExpression,
            _ => null
        };
}