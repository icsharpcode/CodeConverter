using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Simplification;

namespace ICSharpCode.CodeConverter.Common;

/// <summary>
/// Judges the casts in VB arguments that Roslyn's VB cast reducer gets wrong, before the simplifier sees them:
/// <list type="bullet">
/// <item>A cast of Nothing in an argument throws a NullReferenceException in CastAnalyzer.CastPassedToParamArrayDefinitelyCantBeRemoved
/// when Roslyn finds no parameter for the argument, which fails the simplification of the whole file. That's so for a tuple element,
/// a RaiseEvent argument, an argument in the expanded form of a ParamArray, and any call that doesn't bind to exactly one symbol,
/// which can come about during the reduction itself (e.g. a name reduced to one that binds to something else). So no such cast is left to Roslyn,
/// nor one within another cast that Roslyn might remove.</item>
/// <item>A cast of Nothing in an attribute argument is removed even when the attribute's constructor is ambiguous without it.</item>
/// <item>A cast in a constructor argument is removed even when another constructor is called without it, because
/// SpeculationAnalyzer.ExpressionMightReferenceMember doesn't cover an object creation. So is a cast of a value the argument may take,
/// e.g. in "If(b, CInt(l), 0)", "CLng(x) + y" or a lambda's return value, which decides the argument's type too.</item>
/// </list>
/// The casts of a call are judged one at a time in source order: a cast goes when the call binds to the same member without it
/// and without the ones that went before it. One binding per cast keeps this linear.
/// What stays is enough for the member C# chose, but isn't always the smallest set: a cast kept early isn't tried again
/// after a later one went, and another order could keep fewer.
/// https://github.com/dotnet/roslyn/blob/main/src/Workspaces/SharedUtilitiesAndExtensions/Compiler/VisualBasic/Utilities/CastAnalyzer.vb
/// </summary>
/// <remarks>
/// A constructor argument cast of another value that may go is left to Roslyn, which can still keep it for the value it converts (e.g. CInt of a Long
/// for a Long parameter. For an Object parameter Roslyn removes a cast that changes what is boxed, e.g. CLng of an Integer: not solved here).
/// The casts after it are judged as if it went. Should the call bind differently when Roslyn keeps them all, every cast of the call is kept.
/// A cast the simplifier isn't given stays, e.g. a TryCast or CInt(GetValue()), so the casts after it aren't judged as if it went.
/// A cast of a cast is judged like any other, from the outside in: of CObj(CStr(x)), CObj stays where it chooses the constructor, then CStr is Roslyn's to judge.
/// </remarks>
internal class VbArgumentCastReduction
{
    public static VbArgumentCastReduction None { get; } = new(ImmutableHashSet<SyntaxNode>.Empty, ImmutableHashSet<SyntaxNode>.Empty);

    private VbArgumentCastReduction(ImmutableHashSet<SyntaxNode> redundantCasts, ImmutableHashSet<SyntaxNode> castsToKeep)
    {
        RedundantCasts = redundantCasts;
        CastsToKeep = castsToKeep;
    }

    /// <summary>Casts to remove here: those of Nothing, since the simplifier can't be given them, and those to the type their operand has already</summary>
    public ImmutableHashSet<SyntaxNode> RedundantCasts { get; }

    /// <summary>Casts the simplifier mustn't be given. SyntaxGenerator annotates the casts it creates for simplification.</summary>
    public ImmutableHashSet<SyntaxNode> CastsToKeep { get; }

    /// <param name="nodesNotSimplified">Nodes the simplifier isn't given, e.g. a TryCast or a call without arguments, and those around them: a cast among them stays</param>
    public static VbArgumentCastReduction Analyze(SyntaxNode root, SemanticModel semanticModel, ISet<SyntaxNode> nodesNotSimplified, CancellationToken cancellationToken)
    {
        var redundantCasts = ImmutableHashSet.CreateBuilder<SyntaxNode>();
        var castsToKeep = ImmutableHashSet.CreateBuilder<SyntaxNode>();

        var casts = root.DescendantNodes().OfType<VBSyntax.ExpressionSyntax>().Where(e => GetCastOperandOrNull(e) != null).ToArray();
        var castsToJudge = casts.Where(c => GetArgumentOfNestOrNull(c) is { } argument
            ? GetInnermostOperand(c).IsKind(VBasic.SyntaxKind.NothingLiteralExpression) || GetCallOrNull(argument) is VBSyntax.ObjectCreationExpressionSyntax
            : GetArgumentDecidedByOrNull(c) is { } decided && GetCallOrNull(decided) is VBSyntax.ObjectCreationExpressionSyntax);

        foreach (var castsInCall in castsToJudge.GroupBy(c => GetCallOrNull(GetArgumentDecidedByOrNull(c)))) {
            var removedHere = new List<VBSyntax.ExpressionSyntax>();
            var leftToRoslyn = new List<VBSyntax.ExpressionSyntax>();
            var kept = new List<VBSyntax.ExpressionSyntax>();
            foreach (var cast in castsInCall) {
                bool isNothingArgument = IsCastOfNothing(cast) && GetEnclosingCastsOfNest(cast).All(removedHere.Contains);
                if (IsCastOfNothing(cast) && !isNothingArgument) {
                    // Within a kept cast it's no argument, so Roslyn can judge it. Otherwise it would become one when Roslyn removes the cast around it.
                    if (!cast.Ancestors().Any(kept.Contains)) kept.Add(cast);
                    continue;
                }
                bool convertsToOwnType = GetArgumentOfNestOrNull(cast) != null && ConvertsToOwnType(cast, semanticModel, cancellationToken);
                bool judgedHere = isNothingArgument || convertsToOwnType;
                bool redundant = convertsToOwnType || castsInCall.Key != null
                    && (!isNothingArgument || NothingKeepsItsValueWithoutCast(cast, castsInCall.Key, semanticModel, cancellationToken))
                    && BindsToSameSymbolWithout(castsInCall.Key, removedHere.Concat(leftToRoslyn).Append(cast).ToArray(), semanticModel, cancellationToken);
                // Casts added by Roslyn's expansion are annotated, so it removes them even though the simplifier isn't given them
                bool stays = redundant && !judgedHere && nodesNotSimplified.Contains(cast) && !cast.HasAnnotation(Simplifier.Annotation);
                if (!stays) (!redundant ? kept : judgedHere ? removedHere : leftToRoslyn).Add(cast);
            }

            // Roslyn doesn't simplify a node that has a kept cast within, and may not remove the others
            kept.AddRange(leftToRoslyn.Where(l => l.DescendantNodes().Any(kept.Contains)));
            bool roslynKeepingItsCastsChangesTheCall = leftToRoslyn.Any() && removedHere.Any()
                && !BindsToSameSymbolWithout(castsInCall.Key, removedHere, semanticModel, cancellationToken);
            if (roslynKeepingItsCastsChangesTheCall) castsToKeep.UnionWith(castsInCall);
            else {
                castsToKeep.UnionWith(kept);
                redundantCasts.UnionWith(removedHere);
            }
        }

        return new VbArgumentCastReduction(redundantCasts.ToImmutable(), castsToKeep.ToImmutable());
    }

    /// <remarks>The parentheses of the value go too: what stays in their place is an argument, or the operand of the cast around it</remarks>
    public static SyntaxNode WithoutCast(SyntaxNode cast) => GetCastOperandOrNull(cast).SkipIntoParens().WithTriviaFrom(cast);

    private static bool IsCastOfNothing(VBSyntax.ExpressionSyntax cast) => GetCastOperandOrNull(cast).SkipIntoParens().IsKind(VBasic.SyntaxKind.NothingLiteralExpression);

    /// <summary>What the casts of a nest convert, e.g. x for both casts of CObj(CStr(x))</summary>
    private static VBSyntax.ExpressionSyntax GetInnermostOperand(VBSyntax.ExpressionSyntax cast)
    {
        while (GetCastOperandOrNull(cast) is { } operand) cast = operand.SkipIntoParens();
        return cast;
    }

    private static IEnumerable<VBSyntax.ExpressionSyntax> GetEnclosingCastsOfNest(VBSyntax.ExpressionSyntax cast)
    {
        for (cast = cast.OutermostParenthesizedOrSelf(); cast.Parent is VBSyntax.ExpressionSyntax outerCast && GetCastOperandOrNull(outerCast) == cast; cast = outerCast.OutermostParenthesizedOrSelf()) {
            yield return outerCast;
        }
    }

    /// <summary>
    /// E.g. the outer cast of CStr(CStr(o)), which the conversion can put around the one in the source. It's removed here, since Roslyn doesn't
    /// simplify it when the inner one is kept.
    /// </summary>
    private static bool ConvertsToOwnType(VBSyntax.ExpressionSyntax cast, SemanticModel semanticModel, CancellationToken cancellationToken) =>
        semanticModel.GetTypeInfo(cast, cancellationToken).Type is { TypeKind: not TypeKind.Error } castType
        && SymbolEqualityComparer.Default.Equals(castType, semanticModel.GetTypeInfo(GetCastOperandOrNull(cast).SkipIntoParens(), cancellationToken).Type);

    private static VBSyntax.ExpressionSyntax GetCastOperandOrNull(SyntaxNode node) => node switch {
        VBSyntax.CastExpressionSyntax cast => cast.Expression,
        VBSyntax.PredefinedCastExpressionSyntax predefinedCast => predefinedCast.Expression,
        _ => null
    };

    private static VBSyntax.ArgumentSyntax GetArgumentOrNull(VBSyntax.ExpressionSyntax expression) =>
        expression.OutermostParenthesizedOrSelf().Parent as VBSyntax.ArgumentSyntax;

    /// <summary>The argument that <paramref name="expression"/> or a cast of it is, e.g. for both casts of CObj(CStr(x))</summary>
    private static VBSyntax.ArgumentSyntax GetArgumentOfNestOrNull(VBSyntax.ExpressionSyntax expression) =>
        GetArgumentOrNull(GetEnclosingCastsOfNest(expression).LastOrDefault() ?? expression);

    /// <summary>
    /// The argument that <paramref name="cast"/> or a cast of it is, or whose type it decides as a value the argument may take:
    /// a branch of If, an operand of an arithmetic operator, or a lambda's return value.
    /// </summary>
    /// <remarks>
    /// A cast of Nothing only fails Roslyn as an argument. A cast deeper in an argument isn't removed here even when it converts to
    /// its operand's own type: what stays in its place can need the parentheses it had, and a lambda parameter's type comes from the constructor chosen.
    /// </remarks>
    private static VBSyntax.ArgumentSyntax GetArgumentDecidedByOrNull(VBSyntax.ExpressionSyntax cast)
    {
        if (GetArgumentOfNestOrNull(cast) is { } argument) return argument;
        if (IsCastOfNothing(cast)) return null;
        SyntaxNode value = cast;
        while (true) {
            switch (value.Parent) {
                case VBSyntax.ArgumentSyntax a:
                    return a;
                case VBSyntax.ParenthesizedExpressionSyntax or VBSyntax.BinaryConditionalExpressionSyntax or VBSyntax.UnaryExpressionSyntax:
                case VBSyntax.TernaryConditionalExpressionSyntax t when t.Condition != value:
                case VBSyntax.BinaryExpressionSyntax b when IsArithmetic(b):
                case VBSyntax.SingleLineLambdaExpressionSyntax:
                case VBSyntax.ExpressionSyntax outerCast when GetCastOperandOrNull(outerCast) == value:
                    value = value.Parent;
                    break;
                case VBSyntax.ReturnStatementSyntax r when r.FirstAncestorOrSelf<VBSyntax.LambdaExpressionSyntax>() is VBSyntax.MultiLineLambdaExpressionSyntax lambda:
                    value = lambda;
                    break;
                default:
                    return null;
            }
        }
    }

    private static bool IsArithmetic(VBSyntax.BinaryExpressionSyntax binary) => binary.Kind() is VBasic.SyntaxKind.AddExpression or VBasic.SyntaxKind.SubtractExpression
        or VBasic.SyntaxKind.MultiplyExpression or VBasic.SyntaxKind.DivideExpression or VBasic.SyntaxKind.IntegerDivideExpression or VBasic.SyntaxKind.ModuloExpression
        or VBasic.SyntaxKind.ExponentiateExpression or VBasic.SyntaxKind.LeftShiftExpression or VBasic.SyntaxKind.RightShiftExpression
        or VBasic.SyntaxKind.AndExpression or VBasic.SyntaxKind.OrExpression or VBasic.SyntaxKind.ExclusiveOrExpression;

    /// <summary>The invocation, object creation, attribute or RaiseEvent statement the argument is passed to, also as an element of a tuple</summary>
    private static SyntaxNode GetCallOrNull(VBSyntax.ArgumentSyntax argument)
    {
        while (argument.Parent is VBSyntax.TupleExpressionSyntax tuple) {
            argument = GetArgumentOfNestOrNull(tuple);
            if (argument == null) return null;
        }
        return argument.Parent is VBSyntax.ArgumentListSyntax { Parent: VBSyntax.ExpressionSyntax or VBSyntax.AttributeSyntax or VBSyntax.RaiseEventStatementSyntax } argumentList ? argumentList.Parent : null;
    }

    /// <summary>
    /// Nothing is the default value of the type it's converted to, e.g. CInt(Nothing) is 0 for an Object parameter, which a bare Nothing isn't.
    /// For a ParamArray, a bare Nothing is the array itself rather than its one element. (So is CObj(Nothing) to VB, which this doesn't solve:
    /// only New Object() {Nothing} passes one null element to a ParamArray of Object.)
    /// </summary>
    private static bool NothingKeepsItsValueWithoutCast(VBSyntax.ExpressionSyntax cast, SyntaxNode call, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (semanticModel.GetTypeInfo(cast, cancellationToken).Type is not { TypeKind: not TypeKind.Error } castType) return false;
        var argument = GetArgumentOfNestOrNull(cast);
        var arguments = (argument.Parent as VBSyntax.ArgumentListSyntax)?.Arguments ?? default;
        var parameters = GetCalledOrOnlyCandidateOrNull(call, semanticModel, cancellationToken)?.GetParameters() ?? ImmutableArray<IParameterSymbol>.Empty;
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

    /// <remarks>
    /// An event has one signature, so there's no other one for its arguments to choose. Nor is there for a call that doesn't bind
    /// even with its casts (e.g. for an error in another argument) and has no second candidate.
    /// </remarks>
    private static bool BindsToSameSymbolWithout(SyntaxNode call, IReadOnlyCollection<VBSyntax.ExpressionSyntax> casts, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (call is VBSyntax.RaiseEventStatementSyntax) return true;
        var symbolInfo = semanticModel.GetSymbolInfo(call, cancellationToken);
        if (symbolInfo.Symbol == null) return symbolInfo.CandidateSymbols.Length <= 1;
        var callWithoutCasts = WithConditionalAccessReceivers(call.ReplaceNodes(casts, (_, cast) => WithoutCast(cast)), call);
        var symbolWithoutCasts = callWithoutCasts is VBSyntax.AttributeSyntax attribute
            ? VBasic.VisualBasicExtensions.GetSpeculativeSymbolInfo(semanticModel, call.SpanStart, attribute).Symbol
            : semanticModel.GetSpeculativeSymbolInfo(call.SpanStart, callWithoutCasts, SpeculativeBindingOption.BindAsExpression).Symbol;
        return SymbolEqualityComparer.Default.Equals(symbolInfo.Symbol, symbolWithoutCasts);
    }

    private static ISymbol GetCalledOrOnlyCandidateOrNull(SyntaxNode call, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var symbolInfo = semanticModel.GetSymbolInfo(call, cancellationToken);
        return symbolInfo.Symbol ?? (symbolInfo.CandidateSymbols.Length == 1 ? symbolInfo.CandidateSymbols[0] : null);
    }

    /// <summary>
    /// The call in <c>x?.y?.M(a)</c> is <c>.M(a)</c>, which doesn't bind on its own, so it's bound as <c>x.y.M(a)</c>.
    /// Where that doesn't bind to the same member (e.g. x is a nullable value type, whose members x.y doesn't reach), the casts stay.
    /// </summary>
    private static SyntaxNode WithConditionalAccessReceivers(SyntaxNode callWithoutCasts, SyntaxNode call)
    {
        foreach (var conditionalAccess in call.Ancestors().OfType<VBSyntax.ConditionalAccessExpressionSyntax>().Where(c => c.WhenNotNull.Span.Contains(call.Span))) {
            var implicitReceiverAccess = callWithoutCasts.DescendantNodesAndSelf(n => n is not VBSyntax.ArgumentListSyntax).FirstOrDefault(n =>
                n is VBSyntax.MemberAccessExpressionSyntax { Expression: null } or VBSyntax.InvocationExpressionSyntax { Expression: null });
            if (implicitReceiverAccess == null || conditionalAccess.Expression == null) break;
            callWithoutCasts = callWithoutCasts.ReplaceNode(implicitReceiverAccess, implicitReceiverAccess is VBSyntax.MemberAccessExpressionSyntax memberAccess
                ? memberAccess.WithExpression(conditionalAccess.Expression)
                : ((VBSyntax.InvocationExpressionSyntax)implicitReceiverAccess).WithExpression(conditionalAccess.Expression));
        }
        return callWithoutCasts;
    }
}
