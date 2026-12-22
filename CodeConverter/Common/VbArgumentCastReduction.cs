using System.Collections.Immutable;

namespace ICSharpCode.CodeConverter.Common;

/// <summary>
/// Judges the casts in VB arguments that Roslyn's VB cast reducer gets wrong, before the simplifier sees them:
/// <list type="bullet">
/// <item>A cast of Nothing in an argument whose parameter Roslyn can't determine throws a NullReferenceException in
/// CastAnalyzer.CastPassedToParamArrayDefinitelyCantBeRemoved, which fails the simplification of the whole file.
/// ArgumentSyntaxExtensions.DetermineParameter finds no parameter for a tuple element, a RaiseEvent argument,
/// an argument in the expanded form of a ParamArray, or a call that doesn't bind to exactly one symbol.</item>
/// <item>A cast in a constructor argument is removed even when another constructor is called without it, because
/// SpeculationAnalyzer.ExpressionMightReferenceMember doesn't cover an object creation.</item>
/// </list>
/// https://github.com/dotnet/roslyn/blob/main/src/Workspaces/SharedUtilitiesAndExtensions/Compiler/VisualBasic/Utilities/CastAnalyzer.vb
/// </summary>
internal class VbArgumentCastReduction
{
    public static VbArgumentCastReduction None { get; } = new(ImmutableHashSet<SyntaxNode>.Empty, ImmutableHashSet<SyntaxNode>.Empty);

    private VbArgumentCastReduction(ImmutableHashSet<SyntaxNode> redundantCasts, ImmutableHashSet<SyntaxNode> castsToKeep)
    {
        RedundantCasts = redundantCasts;
        CastsToKeep = castsToKeep;
    }

    /// <summary>Casts to remove here, since the simplifier can't be given them</summary>
    public ImmutableHashSet<SyntaxNode> RedundantCasts { get; }

    /// <summary>Casts the simplifier mustn't be given. SyntaxGenerator annotates the casts it creates for simplification.</summary>
    public ImmutableHashSet<SyntaxNode> CastsToKeep { get; }

    public static VbArgumentCastReduction Analyze(SyntaxNode root, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var redundantCasts = ImmutableHashSet.CreateBuilder<SyntaxNode>();
        var castsToKeep = ImmutableHashSet.CreateBuilder<SyntaxNode>();

        var argumentCasts = root.DescendantNodes().OfType<VBSyntax.ExpressionSyntax>()
            .Where(e => GetCastOperandOrNull(e) != null && GetArgumentOrNull(e) != null).ToArray();

        var nothingCastsRoslynThrowsFor = argumentCasts
            .Where(c => IsNothing(GetCastOperandOrNull(c)) && !RoslynCanDetermineParameter(GetArgumentOrNull(c), semanticModel, cancellationToken))
            .ToArray();
        foreach (var castsInCall in nothingCastsRoslynThrowsFor.GroupBy(c => GetCallOrNull(GetArgumentOrNull(c)))) {
            var removable = castsInCall.Where(c => NothingStaysNullWithoutCast(c, semanticModel, cancellationToken)).ToArray();
            bool redundant = removable.Any() && castsInCall.Key != null && BindsToSameSymbolWithout(castsInCall.Key, removable, semanticModel, cancellationToken);
            if (redundant) redundantCasts.UnionWith(removable);
            castsToKeep.UnionWith(castsInCall.Except(redundantCasts));
        }

        var constructorArgumentCasts = argumentCasts.Except(nothingCastsRoslynThrowsFor)
            .Where(c => GetArgumentOrNull(c).Parent?.Parent is VBSyntax.ObjectCreationExpressionSyntax);
        foreach (var castsInCreation in constructorArgumentCasts.GroupBy(c => GetArgumentOrNull(c).Parent.Parent)) {
            if (!BindsToSameSymbolWithout(castsInCreation.Key, castsInCreation.ToArray(), semanticModel, cancellationToken)) castsToKeep.UnionWith(castsInCreation);
        }

        return new VbArgumentCastReduction(redundantCasts.ToImmutable(), castsToKeep.ToImmutable());
    }

    /// <remarks>
    /// Also without the casts directly within, e.g. the value of CObj((CStr(x))) is x: once the outer cast is gone, the simplifier is free
    /// to remove the inner one, which then decides the type passed.
    /// </remarks>
    public static SyntaxNode WithoutCast(SyntaxNode cast)
    {
        var value = GetCastOperandOrNull(cast);
        while ((value is VBSyntax.ParenthesizedExpressionSyntax parenthesized ? parenthesized.Expression : GetCastOperandOrNull(value)) is { } inner) value = inner;
        return value.WithTriviaFrom(cast);
    }

    private static VBSyntax.ExpressionSyntax GetCastOperandOrNull(SyntaxNode node) => node switch {
        VBSyntax.CastExpressionSyntax cast => cast.Expression,
        VBSyntax.PredefinedCastExpressionSyntax predefinedCast => predefinedCast.Expression,
        _ => null
    };

    private static VBSyntax.ArgumentSyntax GetArgumentOrNull(VBSyntax.ExpressionSyntax expression) =>
        SkipParentheses(expression).Parent as VBSyntax.ArgumentSyntax;

    private static VBSyntax.ExpressionSyntax SkipParentheses(VBSyntax.ExpressionSyntax expression)
    {
        while (expression.Parent is VBSyntax.ParenthesizedExpressionSyntax parenthesized) expression = parenthesized;
        return expression;
    }

    private static bool IsNothing(VBSyntax.ExpressionSyntax expression)
    {
        while (expression is VBSyntax.ParenthesizedExpressionSyntax parenthesized) expression = parenthesized.Expression;
        return expression.IsKind(VBasic.SyntaxKind.NothingLiteralExpression);
    }

    /// <remarks>Mirrors Roslyn's ArgumentSyntaxExtensions.DetermineParameter as the cast reducer calls it</remarks>
    private static bool RoslynCanDetermineParameter(VBSyntax.ArgumentSyntax argument, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (argument.Parent is not VBSyntax.ArgumentListSyntax argumentList) return false;
        var symbolInfo = semanticModel.GetSymbolInfo(argumentList.Parent, cancellationToken);
        var symbols = symbolInfo.Symbol != null ? ImmutableArray.Create(symbolInfo.Symbol) : symbolInfo.CandidateSymbols;
        if (symbols.Length != 1) return false;
        var parameters = symbols[0].GetParameters();
        return argument is VBSyntax.SimpleArgumentSyntax { NameColonEquals: { } nameColonEquals }
            ? parameters.Any(p => p.Name == nameColonEquals.Name.Identifier.ValueText)
            : argumentList.Arguments.IndexOf(argument) < parameters.Length;
    }

    /// <summary>The invocation, object creation, attribute or RaiseEvent statement the argument is passed to, also as an element of a tuple</summary>
    private static SyntaxNode GetCallOrNull(VBSyntax.ArgumentSyntax argument)
    {
        while (argument.Parent is VBSyntax.TupleExpressionSyntax tuple) {
            argument = GetArgumentOrNull(tuple);
            if (argument == null) return null;
        }
        return argument.Parent is VBSyntax.ArgumentListSyntax { Parent: VBSyntax.ExpressionSyntax or VBSyntax.AttributeSyntax or VBSyntax.RaiseEventStatementSyntax } argumentList ? argumentList.Parent : null;
    }

    /// <summary>
    /// Nothing is the default value of the type it's converted to, e.g. CInt(Nothing) is 0 for an Object parameter, which a bare Nothing isn't.
    /// </summary>
    private static bool NothingStaysNullWithoutCast(VBSyntax.ExpressionSyntax cast, SemanticModel semanticModel, CancellationToken cancellationToken) =>
        semanticModel.GetTypeInfo(cast, cancellationToken).Type is { TypeKind: not TypeKind.Error } castType && (castType.IsReferenceType || castType.IsNullableType());

    /// <remarks>An event has one signature, so there's no other one for its arguments to choose</remarks>
    private static bool BindsToSameSymbolWithout(SyntaxNode call, IReadOnlyCollection<VBSyntax.ExpressionSyntax> casts, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (call is VBSyntax.RaiseEventStatementSyntax) return true;
        if (semanticModel.GetSymbolInfo(call, cancellationToken).Symbol is not { } symbol) return false;
        var callWithoutCasts = call.ReplaceNodes(casts, (_, cast) => WithoutCast(cast));
        var symbolWithoutCasts = callWithoutCasts is VBSyntax.AttributeSyntax attribute
            ? VBasic.VisualBasicExtensions.GetSpeculativeSymbolInfo(semanticModel, call.SpanStart, attribute).Symbol
            : semanticModel.GetSpeculativeSymbolInfo(call.SpanStart, callWithoutCasts, SpeculativeBindingOption.BindAsExpression).Symbol;
        return SymbolEqualityComparer.Default.Equals(symbol, symbolWithoutCasts);
    }
}
