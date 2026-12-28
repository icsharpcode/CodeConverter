using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace ICSharpCode.CodeConverter.CSharp;

internal static class SemanticModelExtensions
{
    /// <summary>
    /// This check is entirely to avoid some unnecessary default initializations so the code looks less cluttered and more like the VB did.
    /// The caller should default to outputting an initializer which is always safe for equivalence/correctness.
    /// </summary>
    public static bool IsDefinitelyAssignedBeforeRead(this SemanticModel semanticModel,
        ISymbol locallyDeclaredSymbol, VBSyntax.ModifiedIdentifierSyntax syntaxForSymbol)
    {
        var methodBlockBaseSyntax = syntaxForSymbol.GetAncestor<VBSyntax.MethodBlockBaseSyntax>();
        var methodFlow = semanticModel.AnalyzeDataFlow(methodBlockBaseSyntax.Statements.First(), methodBlockBaseSyntax.Statements.Last());
        return DefiniteAssignmentAnalyzer.IsDefinitelyAssignedBeforeRead(locallyDeclaredSymbol, methodFlow);
    }

    public static bool IsCapturedByAnyLambdaInMethod(this SemanticModel semanticModel, ISymbol symbol, SyntaxNode vbNode)
    {
        var method = (SyntaxNode)vbNode.FirstAncestorOrSelf<VBSyntax.MethodBlockBaseSyntax>() ?? vbNode.SyntaxTree.GetRoot();
        return method.DescendantNodes().Where(n => n is VBSyntax.LambdaExpressionSyntax or VBSyntax.QueryExpressionSyntax)
            .SelectMany(lambda => lambda.DescendantNodes().OfType<VBSyntax.IdentifierNameSyntax>())
            .Any(name => string.Equals(name.Identifier.ValueText, symbol.Name, StringComparison.OrdinalIgnoreCase)
                         && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(name).Symbol, symbol));
    }

    public static IOperation GetExpressionOperation(this SemanticModel semanticModel, Microsoft.CodeAnalysis.VisualBasic.Syntax.ExpressionSyntax expressionSyntax)
    {
        var op = semanticModel.GetOperation(expressionSyntax);
        while (true) {
            switch (op) {
                case IArgumentOperation argumentOperation:
                    op = argumentOperation.Value;
                    continue;
                case IConversionOperation conversionOperation:
                    op = conversionOperation.Operand;
                    continue;
                case IParenthesizedOperation parenthesizedOperation:
                    op = parenthesizedOperation.Operand;
                    continue;
                default:
                    return op;
            }
        }
    }

    /// <summary>
    /// Returns true only if expression is static (i.e. doesn't reference the containing instance)
    /// </summary>
    public static bool IsDefinitelyStatic(this SemanticModel semanticModel, VBSyntax.ExpressionSyntax e)
    {
        var instanceReferenceOperations = semanticModel.GetOperation(e).DescendantsAndSelf().OfType<IInstanceReferenceOperation>().ToArray();
        return !instanceReferenceOperations.Any(x => x.ReferenceKind == InstanceReferenceKind.ContainingTypeInstance);
    }

    /// <summary>
    /// True for constants, arrays of them, and objects of library types created without arguments. These don't depend on when or how often they're evaluated.
    /// </summary>
    public static bool IsSameWheneverEvaluated(this SemanticModel semanticModel, VBSyntax.ExpressionSyntax e)
    {
        // Even as a constant, a local can't be used outside its method
        if (e.DescendantNodesAndSelf().OfType<VBSyntax.IdentifierNameSyntax>().Any(n => semanticModel.GetSymbolInfo(n).Symbol is ILocalSymbol or IParameterSymbol)) return false;
        return semanticModel.GetConstantValue(e).HasValue || semanticModel.GetOperation(e) is { } operation && operation.DescendantsAndSelf().All(o =>
            o is { ConstantValue.HasValue: true } or IArrayCreationOperation or IArrayInitializerOperation or IConversionOperation { OperatorMethod: null } ||
            o is IObjectCreationOperation { Arguments.Length: 0, Constructor: { } constructor } && !constructor.ContainingType.IsDefinedInSource());
    }

    /// <returns>The ISymbol if available in this document, otherwise null</returns>
    /// <remarks>It's possible to use semanticModel.GetSpeculativeSymbolInfo(...) if you know (or can approximate) the position where the symbol would have been in the original document.</remarks>
    public static TSymbol GetSymbolInfoInDocument<TSymbol>(this SemanticModel semanticModel, SyntaxNode node) where TSymbol : class, ISymbol
    {
        return semanticModel.SyntaxTree == node.SyntaxTree ? semanticModel.GetSymbolInfo(node).ExtractBestMatch<TSymbol>() : null;
    }

    public static RefConversion NeedsVariableForArgument(this SemanticModel semanticModel, VBasic.Syntax.ArgumentSyntax node, RefKind refKind)
    {
        if (refKind == RefKind.None) return RefConversion.Inline;
        if (!(node is VBSyntax.SimpleArgumentSyntax sas) || sas is { Expression: VBSyntax.ParenthesizedExpressionSyntax }) return RefConversion.PreAssigment;
        var expression = sas.Expression;

        return semanticModel.IsReadOnlyAutoPropertySettableHere(expression) ? RefConversion.PreAndPostAssignment : semanticModel.GetRefConversionForExpression(expression);
    }

    /// <remarks>VB lets a constructor or initializer set these ByRef, except within an initializer's With { .X = ... }. An overridable one has no private setter in C#, so couldn't be set from a local function.</remarks>
    private static bool IsReadOnlyAutoPropertySettableHere(this SemanticModel semanticModel, VBSyntax.ExpressionSyntax expression) =>
        semanticModel.GetSymbolInfoInDocument<ISymbol>(expression) is IPropertySymbol { IsReadOnly: true, IsAbstract: false } property && !property.HasVirtualDispatch() &&
        property.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is VBSyntax.PropertyStatementSyntax { Parent: not VBSyntax.PropertyBlockSyntax }) &&
        (property.IsStatic || expression is VBSyntax.IdentifierNameSyntax or VBSyntax.MemberAccessExpressionSyntax { Expression: VBSyntax.MeExpressionSyntax }) &&
        semanticModel.GetEnclosingSymbol(expression.SpanStart) is { } member && member.IsStatic == property.IsStatic &&
        member.ContainingType.Equals(property.ContainingType, SymbolEqualityComparer.Default) &&
        (member is IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } ||
         member is IFieldSymbol or IPropertySymbol && !expression.Ancestors().OfType<VBSyntax.ObjectMemberInitializerSyntax>().Any());

    public static RefConversion GetRefConversionForExpression(this SemanticModel semanticModel, VBasic.Syntax.ExpressionSyntax expression)
    {
        RefConversion GetRefConversion(VBSyntax.ExpressionSyntax expr)
        {
            var symbolInfo = semanticModel.GetSymbolInfoInDocument<ISymbol>(expr);
            if (symbolInfo is IPropertySymbol { ReturnsByRef: false, ReturnsByRefReadonly: false } propertySymbol) {
                // a property in VB.NET code can be ReturnsByRef if it's defined in a C# assembly the VB.NET code references
                return propertySymbol.IsReadOnly ? RefConversion.PreAssigment : RefConversion.PreAndPostAssignment;
            } else if (symbolInfo is IFieldSymbol { IsConst: true } or ILocalSymbol { IsConst: true }) {
                return RefConversion.PreAssigment;
            } else if (symbolInfo is IMethodSymbol { ReturnsByRef: false, ReturnsByRefReadonly: false }) {
                // a method in VB.NET code can be ReturnsByRef if it's defined in a C# assembly the VB.NET code references
                return RefConversion.PreAssigment;
            }

            if (DeclaredInUsing(symbolInfo)) return RefConversion.PreAssigment;

            if (expr is VBasic.Syntax.IdentifierNameSyntax || expr is VBSyntax.MemberAccessExpressionSyntax ||
                IsRefArrayAcces(expr)) {

                var typeInfo = semanticModel.GetTypeInfo(expr);
                bool isTypeMismatch = typeInfo.Type == null || !typeInfo.Type.Equals(typeInfo.ConvertedType, SymbolEqualityComparer.IncludeNullability);

                if (isTypeMismatch) {
                    return RefConversion.PreAndPostAssignment;
                }

                return RefConversion.Inline;
            }

            return RefConversion.PreAssigment;
        }

        bool IsRefArrayAcces(VBSyntax.ExpressionSyntax expr)
        {
            if (!(expr is VBSyntax.InvocationExpressionSyntax ies)) return false;
            var op = semanticModel.GetOperation(ies);
            return (op.IsArrayElementAccess() || IsReturnsByRefPropertyElementAccess(op))
                && GetRefConversion(ies.Expression) == RefConversion.Inline;

            static bool IsReturnsByRefPropertyElementAccess(IOperation op)
            {
                return op.IsPropertyElementAccess()
                 && op is IPropertyReferenceOperation { Property: { } prop }
                 && (prop.ReturnsByRef || prop.ReturnsByRefReadonly);
            }
        }

        return GetRefConversion((VBSyntax.ExpressionSyntax)expression);
    }

    private static bool DeclaredInUsing(ISymbol symbolInfo)
    {
        return symbolInfo?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()?.Parent?.Parent?.IsKind(VBasic.SyntaxKind.UsingStatement) == true;
    }

    /// <summary>
    /// https://github.com/icsharpcode/CodeConverter/issues/324
    /// https://github.com/icsharpcode/CodeConverter/issues/310
    /// </summary>
    public enum RefConversion
    {
        /// <summary>
        /// e.g. Normal field, parameter or local
        /// </summary>
        Inline,
        /// <summary>
        /// Needs assignment before and/or after
        /// e.g. Method/Property result
        /// </summary>
        PreAssigment,
        /// <summary>
        /// Needs assignment before and/or after
        /// i.e. Property
        /// </summary>
        PreAndPostAssignment
    }
}