using System.Collections.Immutable;

namespace ICSharpCode.CodeConverter.Common;

/// <summary>
/// Judges the casts in VB arguments that Roslyn's VB cast reducer gets wrong, before the simplifier sees them:
/// <list type="bullet">
/// <item>A cast of Nothing in an argument throws a NullReferenceException in CastAnalyzer.CastPassedToParamArrayDefinitelyCantBeRemoved
/// when Roslyn finds no parameter for the argument, which fails the simplification of the whole file. That's so for a tuple element,
/// a RaiseEvent argument, an argument in the expanded form of a ParamArray, and any call that doesn't bind to exactly one symbol,
/// which can come about during the reduction itself (e.g. a name reduced to one that binds to something else). So no such cast is left to Roslyn.</item>
/// <item>A cast of Nothing in an attribute argument is removed even when the attribute's constructor is ambiguous without it.</item>
/// <item>A cast in a constructor argument is removed even when another constructor is called without it, because
/// SpeculationAnalyzer.ExpressionMightReferenceMember doesn't cover an object creation.</item>
/// </list>
/// The casts of a call are judged one at a time in source order: a cast goes when the call binds to the same member without it
/// and without the ones that went before it. One binding per cast keeps this linear.
/// What stays is enough for the member C# chose, but isn't always the smallest set: a cast kept early isn't tried again
/// after a later one went, and another order could keep fewer.
/// https://github.com/dotnet/roslyn/blob/main/src/Workspaces/SharedUtilitiesAndExtensions/Compiler/VisualBasic/Utilities/CastAnalyzer.vb
/// </summary>
/// <remarks>
/// A constructor argument cast of another value that may go is left to Roslyn, which can still keep it for the value it converts (e.g. CInt of a Long).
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

    /// <summary>Casts of Nothing to remove here, since the simplifier can't be given them</summary>
    public ImmutableHashSet<SyntaxNode> RedundantCasts { get; }

    /// <summary>Casts the simplifier mustn't be given. SyntaxGenerator annotates the casts it creates for simplification.</summary>
    public ImmutableHashSet<SyntaxNode> CastsToKeep { get; }

    public static VbArgumentCastReduction Analyze(SyntaxNode root, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var redundantCasts = ImmutableHashSet.CreateBuilder<SyntaxNode>();
        var castsToKeep = ImmutableHashSet.CreateBuilder<SyntaxNode>();

        var argumentCasts = root.DescendantNodes().OfType<VBSyntax.ExpressionSyntax>()
            .Where(e => GetCastOperandOrNull(e) != null && GetArgumentOrNull(e) != null).ToArray();
        var nothingCasts = argumentCasts
            .Where(c => GetCastOperandOrNull(c).SkipIntoParens().IsKind(VBasic.SyntaxKind.NothingLiteralExpression))
            .ToImmutableHashSet();
        var castsToJudge = argumentCasts.Where(c => nothingCasts.Contains(c) || IsConstructorArgument(c));

        foreach (var castsInCall in castsToJudge.GroupBy(c => GetCallOrNull(GetArgumentOrNull(c)))) {
            var removedHere = new List<VBSyntax.ExpressionSyntax>();
            var leftToRoslyn = new List<VBSyntax.ExpressionSyntax>();
            foreach (var cast in castsInCall) {
                bool judgedHere = nothingCasts.Contains(cast);
                bool redundant = castsInCall.Key != null && (!judgedHere || NothingKeepsItsValueWithoutCast(cast, castsInCall.Key, semanticModel, cancellationToken))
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
        expression.OutermostParenthesizedOrSelf().Parent as VBSyntax.ArgumentSyntax;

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
    /// For a ParamArray, a bare Nothing is the array itself rather than its one element.
    /// </summary>
    private static bool NothingKeepsItsValueWithoutCast(VBSyntax.ExpressionSyntax cast, SyntaxNode call, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (semanticModel.GetTypeInfo(cast, cancellationToken).Type is not { TypeKind: not TypeKind.Error } castType) return false;
        var argument = GetArgumentOrNull(cast);
        var arguments = (argument.Parent as VBSyntax.ArgumentListSyntax)?.Arguments ?? default;
        var parameters = semanticModel.GetSymbolInfo(call, cancellationToken).Symbol?.GetParameters() ?? ImmutableArray<IParameterSymbol>.Empty;
        bool isNamed = argument is VBSyntax.SimpleArgumentSyntax { NameColonEquals: not null };
        var parameter = isNamed
            ? parameters.FirstOrDefault(p => CaseInsensitiveComparison.Equals(p.Name, ((VBSyntax.SimpleArgumentSyntax)argument).NameColonEquals.Name.Identifier.ValueText))
            : parameters.ElementAtOrDefault(Math.Min(arguments.IndexOf(argument), parameters.Length - 1));
        var typeWithoutCast = parameter?.Type;
        if (parameter is { IsParams: true, Type: IArrayTypeSymbol paramArrayType } && !SymbolEqualityComparer.Default.Equals(castType, paramArrayType)) {
            bool isOnlyElement = isNamed || arguments.Count == parameters.Length;
            if (isOnlyElement) return false;
            typeWithoutCast = paramArrayType.ElementType;
        }
        return castType.IsReferenceType || castType.IsNullableType() || SymbolEqualityComparer.Default.Equals(castType, typeWithoutCast);
    }

    /// <remarks>An event has one signature, so there's no other one for its arguments to choose</remarks>
    private static bool BindsToSameSymbolWithout(SyntaxNode call, IReadOnlyCollection<VBSyntax.ExpressionSyntax> casts, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (call is VBSyntax.RaiseEventStatementSyntax) return true;
        if (semanticModel.GetSymbolInfo(call, cancellationToken).Symbol is not { } symbol) return false;
        var callWithoutCasts = WithConditionalAccessReceiver(call.ReplaceNodes(casts, (_, cast) => WithoutCast(cast)), call);
        var symbolWithoutCasts = callWithoutCasts is VBSyntax.AttributeSyntax attribute
            ? VBasic.VisualBasicExtensions.GetSpeculativeSymbolInfo(semanticModel, call.SpanStart, attribute).Symbol
            : semanticModel.GetSpeculativeSymbolInfo(call.SpanStart, callWithoutCasts, SpeculativeBindingOption.BindAsExpression).Symbol;
        return SymbolEqualityComparer.Default.Equals(symbol, symbolWithoutCasts);
    }

    /// <summary>
    /// The call in <c>x?.M(a)</c> is <c>.M(a)</c>, which doesn't bind on its own, so it's bound as <c>x.M(a)</c>.
    /// That finds no member where the receiver is a nullable value type, and the casts stay.
    /// </summary>
    private static SyntaxNode WithConditionalAccessReceiver(SyntaxNode callWithoutCasts, SyntaxNode call)
    {
        var implicitReceiverAccess = callWithoutCasts.DescendantNodesAndSelf(n => n is not VBSyntax.ArgumentListSyntax).FirstOrDefault(n =>
            n is VBSyntax.MemberAccessExpressionSyntax { Expression: null } or VBSyntax.InvocationExpressionSyntax { Expression: null });
        var receiver = call.Ancestors().OfType<VBSyntax.ConditionalAccessExpressionSyntax>().FirstOrDefault()?.Expression;
        if (implicitReceiverAccess == null || receiver == null) return callWithoutCasts;
        return callWithoutCasts.ReplaceNode(implicitReceiverAccess, implicitReceiverAccess is VBSyntax.MemberAccessExpressionSyntax memberAccess
            ? memberAccess.WithExpression(receiver)
            : ((VBSyntax.InvocationExpressionSyntax)implicitReceiverAccess).WithExpression(receiver));
    }
}
