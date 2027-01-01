using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;
using SyntaxFactory = Microsoft.CodeAnalysis.VisualBasic.SyntaxFactory;
using SyntaxKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;

namespace ICSharpCode.CodeConverter.VB;

/// <summary>
/// VB doesn't allow ParamArray on a delegate's parameter (BC33009), so a delegate's params array parameter is declared as a plain array,
/// and a call that C# makes in expanded form passes its params arguments in an array of their own: <c>New Integer() {1, 2}</c>,
/// or <c>New Integer() {}</c> for none. A call in normal form already passes the array.
/// A params collection (C# 13) isn't converted either way.
/// https://learn.microsoft.com/en-us/dotnet/visual-basic/language-reference/modifiers/paramarray
/// </summary>
internal class DelegateParamsArguments
{
    private readonly SemanticModel _semanticModel;
    private readonly Func<ITypeSymbol, TypeSyntax> _getTypeSyntax;

    public DelegateParamsArguments(SemanticModel semanticModel, Func<ITypeSymbol, TypeSyntax> getTypeSyntax)
    {
        _semanticModel = semanticModel;
        _getTypeSyntax = getTypeSyntax;
    }

    public static bool IsDeclaredAsPlainArray(IParameterSymbol parameter) =>
        parameter is { IsParams: true, Type: IArrayTypeSymbol, ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.DelegateInvoke or MethodKind.AnonymousFunction } };

    /// <remarks>
    /// The params arguments are those no other parameter takes: matching their syntax with the array's elements would miss
    /// a parenthesized argument, whose element is the inner expression.
    /// </remarks>
    public IReadOnlyList<ArgumentSyntax> WithParamsInAnArray(CSSyntax.ArgumentListSyntax csArgumentList, IReadOnlyList<ArgumentSyntax> arguments)
    {
        if (csArgumentList.Parent is not CSSyntax.InvocationExpressionSyntax invocation
            || _semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol { MethodKind: MethodKind.DelegateInvoke } method
            || !method.Parameters.Any(IsDeclaredAsPlainArray)
            || _semanticModel.GetOperation(invocation) is not IInvocationOperation operation
            || operation.Arguments.FirstOrDefault(a => a.ArgumentKind == ArgumentKind.ParamArray) is not
                { Parameter: { Type: IArrayTypeSymbol arrayType } parameter, Value: IArrayCreationOperation { IsImplicit: true } }) {
            return arguments;
        }

        var argumentsOfOtherParameters = new HashSet<SyntaxNode>(operation.Arguments.Where(a => a.ArgumentKind != ArgumentKind.ParamArray).Select(a => a.Syntax));
        var paramsIndexes = Enumerable.Range(0, csArgumentList.Arguments.Count).Where(i => !argumentsOfOtherParameters.Contains(csArgumentList.Arguments[i])).ToArray();
        var elementType = _getTypeSyntax(arrayType.ElementType);
        var nested = elementType as ArrayTypeSyntax;
        var array = SyntaxFactory.ArrayCreationExpression(SyntaxFactory.Token(SyntaxKind.NewKeyword), SyntaxFactory.List<AttributeListSyntax>(),
            nested?.ElementType ?? elementType, null, SyntaxFactory.List((nested?.RankSpecifiers ?? default).Prepend(SyntaxFactory.ArrayRankSpecifier())),
            SyntaxFactory.CollectionInitializer(SyntaxFactory.SeparatedList(paramsIndexes.Select(i => ((SimpleArgumentSyntax)arguments[i]).Expression))));
        var withArray = arguments.Where((_, i) => !paramsIndexes.Contains(i)).ToList();
        var name = paramsIndexes.Select(i => arguments[i]).OfType<SimpleArgumentSyntax>().Select(a => a.NameColonEquals).FirstOrDefault(n => n != null)
                   ?? (!paramsIndexes.Any() && withArray.OfType<SimpleArgumentSyntax>().Any(a => a.NameColonEquals != null) ? NameOf(parameter) : null);
        withArray.Insert(paramsIndexes.Any() ? paramsIndexes[0] : withArray.Count, SyntaxFactory.SimpleArgument(name, array));
        return withArray;
    }

    private static NameColonEqualsSyntax NameOf(IParameterSymbol parameter) =>
        SyntaxFactory.NameColonEquals(SyntaxFactory.IdentifierName(CommonConversions.IdentifierEscapedIfKeyword(parameter.Name)));
}
