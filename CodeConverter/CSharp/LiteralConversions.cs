using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using CSSyntaxKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;

namespace ICSharpCode.CodeConverter.CSharp;

internal static class LiteralConversions
{
    private static readonly char[] _vbTypeLiteralNonHexSpecifierCharacters = "%&@!#SILRUsilru".ToCharArray();
    private static readonly char[] _vbTypeLiteralSpecifierCharacters = "%&@!#SILDFRUsildfru".ToCharArray();

    public static ExpressionSyntax GetLiteralExpression(object value, string textForUser = null, ITypeSymbol convertedType = null)
    {
        if (value is string valueTextForCompiler) {
            textForUser = GetQuotedStringTextForUser(textForUser ?? SymbolDisplay.FormatLiteral(valueTextForCompiler, true), valueTextForCompiler);
            return SyntaxFactory.LiteralExpression(CSSyntaxKind.StringLiteralExpression,
                SyntaxFactory.Literal(textForUser, valueTextForCompiler));
        }

        if (value == null)
            return SyntaxFactory.LiteralExpression(CSSyntaxKind.NullLiteralExpression);
        if (value is bool)
            return SyntaxFactory.LiteralExpression((bool)value ? CSSyntaxKind.TrueLiteralExpression : CSSyntaxKind.FalseLiteralExpression);

        // The value is passed as an int from VB expression: "3"
        // Important to use value text, otherwise "10.0" gets coerced to and integer literal of 10 which can change semantics
        var vbLiteralValue = value;
        value = ConvertLiteralNumericValueOrNull(value, convertedType) ?? value;

        var (maybeTextForUser, maybeFullExpression) = ConvertNumericLiteralValueText(textForUser ?? value.ToString(), value, vbLiteralValue);
        if (maybeFullExpression != null) return maybeFullExpression;
        textForUser = maybeTextForUser;

        switch (value)
        {
            case byte b:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, b));
            case sbyte sb:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, sb));
            case short s:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, s));
            case ushort us:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, us));
            case int i:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, i));
            case uint u:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, u));
            case long l:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, l));
            case ulong ul:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, ul));
            case double d:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, d));
            case float f:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, f));
            case decimal dec:
                return NumericLiteral(SyntaxFactory.Literal(textForUser, dec));
            case char c:
                return SyntaxFactory.LiteralExpression(CSSyntaxKind.CharacterLiteralExpression, SyntaxFactory.Literal(c));
            case DateTime dt:
            {
                var valueToOutput = dt.Date.Equals(dt) ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                return SyntaxFactory.ParseExpression("DateTime.Parse(\"" + valueToOutput + "\")");
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(value), value, null);
        }
    }

    private static LiteralExpressionSyntax NumericLiteral(SyntaxToken literal) => SyntaxFactory.LiteralExpression(CSSyntaxKind.NumericLiteralExpression, literal);

    /// <summary>
    /// See LiteralConversions.GetLiteralExpression
    /// These are all the literals where the type will already be correct from the literal declaration
    /// </summary>
    public static object ConvertLiteralNumericValueOrNull(object value, ITypeSymbol vbConvertedType) =>
        vbConvertedType?.SpecialType switch {
            SpecialType.System_Int32 => Convert.ToInt32(value, CultureInfo.InvariantCulture), //Special case since it's the C# default and doesn't need a suffix like the rest
            SpecialType.System_UInt32 => Convert.ToUInt32(value, CultureInfo.InvariantCulture),
            SpecialType.System_Int64 => Convert.ToInt64(value, CultureInfo.InvariantCulture),
            SpecialType.System_UInt64=> Convert.ToUInt64(value, CultureInfo.InvariantCulture),
            SpecialType.System_Single => Convert.ToSingle(value, CultureInfo.InvariantCulture),
            SpecialType.System_Double => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            SpecialType.System_Decimal => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
            _ => null
        };

    internal static string GetQuotedStringTextForUser(string textForUser, string valueTextForCompiler)
    {
        var sourceUnquotedTextForUser = Unquote(textForUser);
        var worthBeingAVerbatimString = IsWorthBeingAVerbatimString(valueTextForCompiler);
        var destQuotedTextForUser =
            $"\"{EscapeQuotes(sourceUnquotedTextForUser, valueTextForCompiler, worthBeingAVerbatimString)}\"";

        return worthBeingAVerbatimString ? "@" + destQuotedTextForUser : destQuotedTextForUser;

    }

    internal static string EscapeQuotes(string unquotedTextForUser, string valueTextForCompiler, bool isVerbatimString)
    {
        if (isVerbatimString) {
            return EscapeVerbatimQuotes(valueTextForCompiler);
        }

        return SymbolDisplay.FormatLiteral(valueTextForCompiler, false).Replace("\"", "\\\"");
    }

    public static string EscapeVerbatimQuotes(string valueTextForCompiler)
    {
        return valueTextForCompiler.Replace("\"", "\"\"");
    }

    internal static string EscapeEscapeChar(string valueTextForCompiler)
    {
        return valueTextForCompiler.Replace("\\", "\\\\");
    }
    private static string Unquote(string quotedText)
    {
        quotedText = quotedText.Replace('”', '"');
        int firstQuoteIndex = quotedText.IndexOf("\"", StringComparison.Ordinal);
        int lastQuoteIndex = quotedText.LastIndexOf("\"", StringComparison.Ordinal);
        var unquoted = quotedText.Substring(firstQuoteIndex + 1, lastQuoteIndex - firstQuoteIndex - 1);
        return unquoted;
    }

    public static bool IsWorthBeingAVerbatimString(string s1)
    {
        return s1.IndexOfAny(new[] {'\r', '\n', '\\'}) > -1 &&
               // Don't use verbatim except for \r\n within a larger string
               s1.Replace("\r\n", "") is {Length: > 0} x && x.IndexOfAny(new[] { '\r', '\n' }) == -1;
    }

    /// <summary>
    ///  https://docs.microsoft.com/en-us/dotnet/visual-basic/programming-guide/language-features/data-types/type-characters
    ///  https://stackoverflow.com/a/166762/1128762
    /// </summary>
    private static (string textForUser, ExpressionSyntax MaybeFullExpression) ConvertNumericLiteralValueText(string textForUser, object value, object vbLiteralValue)
    {
        bool canBeBinaryOrHex = value switch {
            double _ => false,
            float _ => false,
            decimal _ => false,
            _ => true
        };

        textForUser = textForUser.TrimEnd(_vbTypeLiteralNonHexSpecifierCharacters);

        var negativeType = vbLiteralValue switch {
            long and < 0 => CSSyntaxKind.LongKeyword,
            int and < 0 => CSSyntaxKind.IntKeyword,
            short and < 0 => CSSyntaxKind.ShortKeyword,
            _ => CSSyntaxKind.None
        };
        if (negativeType != CSSyntaxKind.None && textForUser.StartsWith("&O", StringComparison.OrdinalIgnoreCase)) textForUser = $"&H{vbLiteralValue:X}"; // C# has no octal literals

        if (canBeBinaryOrHex && (textForUser.StartsWith("&H", StringComparison.OrdinalIgnoreCase) || textForUser.StartsWith("&B", StringComparison.OrdinalIgnoreCase))) {
            textForUser = (textForUser[1] is 'H' or 'h' ? "0x" : "0b") + textForUser.Substring(2);

            // VB reads the digits as a signed value, but C# as an unsigned one if they don't fit the signed type. So for 0x91234567 we generate `unchecked((int)0x91234567)`
            // This way the value looks pretty close to before and remains a compile time constant
            if (negativeType != CSSyntaxKind.None) {
                var digits = NumericLiteral(SyntaxFactory.Literal(textForUser, Convert.ToInt64(vbLiteralValue, CultureInfo.InvariantCulture)));
                return (null, SyntaxFactory.CheckedExpression(CSSyntaxKind.UncheckedExpression,
                    SyntaxFactory.CastExpression(SyntaxFactory.PredefinedType(SyntaxFactory.Token(negativeType)), digits)));
            }
        } else if (textForUser.StartsWith("&", StringComparison.OrdinalIgnoreCase)) {
            textForUser = value.ToString();
        } else {
            textForUser = textForUser.TrimEnd(_vbTypeLiteralSpecifierCharacters);
        }

        if (value switch {
            ulong _ => "UL",
            long _ => "L",
            uint _ => "U",
            int _ => "",
            ushort _ => "",
            short _ => "",
            double _ => "d",
            float _ => "f",
            decimal _ => "m",
            _ => default
        } is { } suffix) {
            textForUser += suffix;
        }

        return (textForUser, null);
    }
}
