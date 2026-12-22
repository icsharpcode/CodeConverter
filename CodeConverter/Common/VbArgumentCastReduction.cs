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
/// The casts of a call are judged one at a time in source order, as Roslyn's reducer does for an invocation: a cast goes when the call
/// binds to the same member without it and without the ones that went before it. One binding per cast keeps this linear.
/// What stays is enough for the member C# chose, but isn't always the smallest set: a cast kept early isn't tried again
/// after a later one went, and another order could keep fewer. Roslyn judges an attribute's casts itself, and keeps more of them.
/// https://github.com/dotnet/roslyn/blob/main/src/Workspaces/SharedUtilitiesAndExtensions/Compiler/VisualBasic/Utilities/CastAnalyzer.vb
/// </summary>
/// <remarks>
/// A constructor argument cast that may go is left to Roslyn, which can still keep it for the value it converts (e.g. CInt of a Long).
/// The casts after it are judged as if it went. Should the call bind differently when Roslyn keeps them all, every cast of the call is kept.
/// </remarks>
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
        var nothingCastsToJudgeHere = argumentCasts
            .Where(c => IsNothing(GetCastOperandOrNull(c)) && !RoslynCanDetermineParameter(GetArgumentOrNull(c), semanticModel, cancellationToken))
            .ToImmutableHashSet();
        var castsToJudge = argumentCasts.Where(c => nothingCastsToJudgeHere.Contains(c) || IsConstructorArgument(c));

        foreach (var castsInCall in castsToJudge.GroupBy(c => GetCallOrNull(GetArgumentOrNull(c)))) {
            var removedHere = new List<VBSyntax.ExpressionSyntax>();
            var leftToRoslyn = new List<VBSyntax.ExpressionSyntax>();
            foreach (var cast in castsInCall) {
                bool judgedHere = nothingCastsToJudgeHere.Contains(cast);
                bool redundant = castsInCall.Key != null && (!judgedHere || NothingStaysNullWithoutCast(cast, semanticModel, cancellationToken))
                    && BindsToSameSymbolWithout(castsInCall.Key, removedHere.Concat(leftToRoslyn).Append(cast).ToArray(), semanticModel, cancellationToken);
                if (!redundant) castsToKeep.Add(cast);
                else if (judgedHere) removedHere.Add(cast);
                else leftToRoslyn.Add(cast);
            }

            bool roslynKeepingItsCastsChangesTheCall = leftToRoslyn.Any() && removedHere.Any()
                && !BindsToSameSymbolWithout(castsInCall.Key, removedHere, semanticModel, cancellationToken);
            if (roslynKeepingItsCastsChangesTheCall) castsToKeep.UnionWith(castsInCall);
            else redundantCasts.UnionWith(removedHere);
        }

        return new VbArgumentCastReduction(redundantCasts.ToImmutable(), castsToKeep.ToImmutable());
    }

    private static bool IsConstructorArgument(VBSyntax.ExpressionSyntax cast) => GetArgumentOrNull(cast).Parent?.Parent is VBSyntax.ObjectCreationExpressionSyntax;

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
