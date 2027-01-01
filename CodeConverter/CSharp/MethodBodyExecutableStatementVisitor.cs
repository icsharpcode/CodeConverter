using System.Collections;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using static Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions;
using SyntaxFactory = Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using Microsoft.CodeAnalysis.Text;
using ICSharpCode.CodeConverter.CSharp.ByRefArguments;
using ICSharpCode.CodeConverter.Util.FromRoslyn;
using ICSharpCode.CodeConverter.VB;
using ICSharpCode.CodeConverter.CSharp.OnError;
using ComparisonKind = ICSharpCode.CodeConverter.CSharp.VisualBasicEqualityComparison.ComparisonKind;

namespace ICSharpCode.CodeConverter.CSharp;

/// <summary>
/// Executable statements - which includes executable blocks such as if statements
/// Maintains state relevant to the called method-like object. A fresh one must be used for each method, and the same one must be reused for statements in the same method
/// </summary>
internal class MethodBodyExecutableStatementVisitor : VBasic.VisualBasicSyntaxVisitor<Task<SyntaxList<StatementSyntax>>>
{
    private readonly VBasic.VisualBasicSyntaxNode _methodNode;
    private readonly SemanticModel _semanticModel;
    private readonly CommentConvertingVisitorWrapper _expressionVisitor;
    private readonly VisualBasicEqualityComparison _visualBasicEqualityComparison;
    private readonly Stack<ExpressionSyntax> _withBlockLhs;
    private readonly HashSet<string> _extraUsingDirectives;
    private readonly HandledEventsAnalysis _handledEventsAnalysis;
    private readonly HashSet<string> _generatedNames = new();
    private readonly HashSet<ILocalSymbol> _localsToInlineInLoop;
    private readonly HashSet<ILocalSymbol> _declaredElsewhere;
    private readonly PerScopeState _perScopeState;
    private VBasic.VisualBasicSyntaxVisitor<Task<SyntaxList<StatementSyntax>>> _statementVisitor;
    private readonly WriteBackPlacement _writeBackPlacement;

    public PulledLocals PulledLocals { get; }
    public bool IsIterator { get; set; }
    public IdentifierNameSyntax ReturnVariable { get; set; }
    public bool HasReturnVariable => ReturnVariable != null;
    /// <summary>How nested statements are converted: every statement is visited through this, whatever its depth.</summary>
    public VBasic.VisualBasicSyntaxVisitor<Task<SyntaxList<StatementSyntax>>> CommentConvertingVisitor { get; private set; }

    /// <summary>Set by the On Error conversion for the shape it emits. Until then, On Error and Resume statements can't be converted.</summary>
    public IOnErrorStatementConverter OnErrorStatementConverter { get; set; }

    private CommonConversions CommonConversions { get; }

    /// <summary>
    /// Lets another class change the conversion of each statement at every nesting depth, without this visitor knowing why.
    /// The decorator sits inside the comment conversion, so comments attach to whatever it returns for the statement.
    /// </summary>
    public void DecorateStatementVisitor(Func<VBasic.VisualBasicSyntaxVisitor<Task<SyntaxList<StatementSyntax>>>, VBasic.VisualBasicSyntaxVisitor<Task<SyntaxList<StatementSyntax>>>> decorate)
    {
        _statementVisitor = decorate(_statementVisitor);
        CommentConvertingVisitor = new CommentConvertingMethodBodyVisitor(_statementVisitor);
    }

    public static async Task<MethodBodyExecutableStatementVisitor> CreateAsync(VisualBasicSyntaxNode node, SemanticModel semanticModel,
        CommentConvertingVisitorWrapper triviaConvertingExpressionVisitor, CommonConversions commonConversions, VisualBasicEqualityComparison visualBasicEqualityComparison,
        Stack<ExpressionSyntax> withBlockLhs, HashSet<string> extraUsingDirectives,
        ITypeContext typeContext, bool isIterator, IdentifierNameSyntax csReturnVariable)
    {
        var solution = commonConversions.Document.Project.Solution;
        var declarationsToInlineInLoop = await solution.GetDescendantsToInlineInLoopAsync(semanticModel, node);
        return new MethodBodyExecutableStatementVisitor(node, semanticModel, triviaConvertingExpressionVisitor, commonConversions, visualBasicEqualityComparison, withBlockLhs, extraUsingDirectives, typeContext, declarationsToInlineInLoop) {
            IsIterator = isIterator,
            ReturnVariable = csReturnVariable,
        };
    }

    private MethodBodyExecutableStatementVisitor(VisualBasicSyntaxNode methodNode, SemanticModel semanticModel,
        CommentConvertingVisitorWrapper expressionVisitor, CommonConversions commonConversions,
        VisualBasicEqualityComparison visualBasicEqualityComparison,
        Stack<ExpressionSyntax> withBlockLhs, HashSet<string> extraUsingDirectives,
        ITypeContext typeContext, HashSet<ILocalSymbol> localsToInlineInLoop)
    {
        _methodNode = methodNode;
        _semanticModel = semanticModel;
        _expressionVisitor = expressionVisitor;
        _visualBasicEqualityComparison = visualBasicEqualityComparison;
        CommonConversions = commonConversions;
        _withBlockLhs = withBlockLhs;
        _extraUsingDirectives = extraUsingDirectives;
        _handledEventsAnalysis = typeContext.HandledEventsAnalysis;
        _perScopeState = typeContext.PerScopeState;
        _writeBackPlacement = new WriteBackPlacement(semanticModel, _generatedNames, typeContext, commonConversions);
        PulledLocals = new PulledLocals(methodNode, semanticModel, commonConversions, localsToInlineInLoop, _generatedNames, _perScopeState.RenamedLocals);
        _statementVisitor = new PerScopeStateVisitorDecorator(this, _perScopeState, semanticModel, _generatedNames, PulledLocals);
        CommentConvertingVisitor = new CommentConvertingMethodBodyVisitor(_statementVisitor);
        _localsToInlineInLoop = localsToInlineInLoop;
        _declaredElsewhere = new HashSet<ILocalSymbol>(localsToInlineInLoop.Concat(PulledLocals.WithoutInitializer), SymbolEqualityComparer.IncludeNullability);
    }

    public override async Task<SyntaxList<StatementSyntax>> DefaultVisit(SyntaxNode node)
    {
        throw new NotImplementedException($"Conversion for {VBasic.VisualBasicExtensions.Kind(node)} not implemented, please report this issue")
            .WithNodeInformation(node);
    }

    public override Task<SyntaxList<StatementSyntax>> VisitOnErrorGoToStatement(VBSyntax.OnErrorGoToStatementSyntax node) =>
        OnErrorStatementConverter is { } converter ? Task.FromResult(converter.ConvertOnError(node)) : DefaultVisit(node);

    public override Task<SyntaxList<StatementSyntax>> VisitOnErrorResumeNextStatement(VBSyntax.OnErrorResumeNextStatementSyntax node) =>
        OnErrorStatementConverter is { } converter ? Task.FromResult(converter.ConvertOnError(node)) : DefaultVisit(node);

    public override Task<SyntaxList<StatementSyntax>> VisitResumeStatement(VBSyntax.ResumeStatementSyntax node) =>
        OnErrorStatementConverter is { } converter ? Task.FromResult(converter.ConvertResume(node)) : DefaultVisit(node);

    public override async Task<SyntaxList<StatementSyntax>> VisitStopOrEndStatement(VBSyntax.StopOrEndStatementSyntax node)
    {
        return SingleStatement(SyntaxFactory.ParseStatement(ConvertStopOrEndToCSharpStatementText(node)));
    }

    private string ConvertStopOrEndToCSharpStatementText(VBSyntax.StopOrEndStatementSyntax node)
    {
        switch (VBasic.VisualBasicExtensions.Kind(node.StopOrEndKeyword)) {
            case VBasic.SyntaxKind.StopKeyword:
                _extraUsingDirectives.Add("System.Diagnostics");
                return "Debugger.Break();";
            case VBasic.SyntaxKind.EndKeyword:
                _extraUsingDirectives.Add("System");
                return "Environment.Exit(0);";
            default:
                throw new NotImplementedException(VBasic.VisualBasicExtensions.Kind(node.StopOrEndKeyword) + " not implemented!");
        }
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitLocalDeclarationStatement(VBSyntax.LocalDeclarationStatementSyntax node)
    {  
        var modifiers = CommonConversions.ConvertModifiers(node.Declarators[0].Names[0], node.Modifiers, TokenContext.Local);
        var isConst = modifiers.Any(a => a.IsKind(SyntaxKind.ConstKeyword));
        var isVBStatic = node.Modifiers.Any(a => a.IsKind(VBasic.SyntaxKind.StaticKeyword));

        var declarations = new List<StatementSyntax>();

        foreach (var declarator in node.Declarators) {
            if (isVBStatic) {
                declarations.AddRange(await ConvertStaticLocalsAsync(declarator));
                continue;
            }
            var (variables, methods) = await SplitVariableDeclarationsAsync(declarator, preferExplicitType: isConst);
            declarations.AddRange(variables.Select(declAndType => SyntaxFactory.LocalDeclarationStatement(modifiers, declAndType.Decl)));
            var localFunctions = methods.Cast<LocalFunctionStatementSyntax>();
            declarations.AddRange(localFunctions);
        }

        return SyntaxFactory.List(declarations);
    }

    /// <summary>
    /// VB initializes a Static local once, when its declaration is first reached, holding a lock. It isn't retried if it throws.
    /// Where that can't be told apart from initializing the field, the initializer stays on the field.
    /// </summary>
    private async Task<IReadOnlyCollection<StatementSyntax>> ConvertStaticLocalsAsync(VBSyntax.VariableDeclaratorSyntax declarator)
    {
        var method = (IMethodSymbol)_semanticModel.GetDeclaredSymbol(declarator.Names[0]).ContainingSymbol;
        var methodName = method.IsConstructor() ? null : (method.AssociatedSymbol ?? method).Name;
        var initializers = new List<StatementSyntax>();
        _perScopeState.PushScope();
        try {
            var (declarations, methods) = await SplitVariableDeclarationsAsync(declarator, preferExplicitType: true);
            initializers.AddRange(methods.Cast<LocalFunctionStatementSyntax>());
            foreach (var (declaration, _, variables) in declarations) {
                foreach (var (csVariable, vbVariable) in variables) {
                    var name = csVariable.Identifier.ValueText;
                    var value = csVariable.Initializer?.Value;
                    if (value == null || CommonConversions.GetInitializers(declarator, vbVariable).All(_semanticModel.IsSameWheneverEvaluated)) {
                        HoistField(name, value, declaration.Type);
                        continue;
                    }
                    initializers.Add(await InitializeOnceAsync(HoistField(name, null, declaration.Type), value, vbVariable.Identifier.ValueText));
                }
            }
        } finally {
            _perScopeState.PopScope();
        }
        return initializers;

        async Task<StatementSyntax> InitializeOnceAsync(ExpressionSyntax field, ExpressionSyntax value, string vbName)
        {
            var isInitialized = HoistField(GetUniqueVariableNameInScope(declarator, vbName + "_Initialized"), null, SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.BoolKeyword)));
            var objectType = SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.ObjectKeyword));
            var lockObject = HoistField(GetUniqueVariableNameInScope(declarator, vbName + "_Lock"), SyntaxFactory.ObjectCreationExpression(objectType).WithArgumentList(SyntaxFactory.ArgumentList()), objectType);
            var initialize = await _perScopeState.CreateBlockAsync(declarator, () => new[] { Assign(field, value) }, _semanticModel);
            // Ahead of anything that could throw
            initialize = initialize.WithStatements(initialize.Statements.Insert(0, Assign(isInitialized, ValidSyntaxFactory.TrueExpression)));
            return SyntaxFactory.LockStatement(lockObject, SyntaxFactory.Block(SyntaxFactory.IfStatement(isInitialized.Negate(), initialize)));
        }

        IdentifierNameSyntax HoistField(string name, ExpressionSyntax initializer, TypeSyntax type)
        {
            _perScopeState.HoistToType(new HoistedFieldFromVbStaticVariable(methodName, name, method.MethodKind, initializer, type, method.IsStatic));
            return ValidSyntaxFactory.IdentifierName(name).WithParentPropertyAccessorKind(method.MethodKind);
        }

        static StatementSyntax Assign(ExpressionSyntax left, ExpressionSyntax right) =>
            SyntaxFactory.ExpressionStatement(SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, left, right));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitAddRemoveHandlerStatement(VBSyntax.AddRemoveHandlerStatementSyntax node)
    {
        var syntaxKind = ConvertAddRemoveHandlerToCSharpSyntaxKind(node);
        return SingleStatement(SyntaxFactory.AssignmentExpression(syntaxKind,
            await node.EventExpression.AcceptAsync<ExpressionSyntax>(_expressionVisitor),
            await node.DelegateExpression.AcceptAsync<ExpressionSyntax>(_expressionVisitor)));
    }

    private static SyntaxKind ConvertAddRemoveHandlerToCSharpSyntaxKind(VBSyntax.AddRemoveHandlerStatementSyntax node)
    {
        switch (node.Kind()) {
            case VBasic.SyntaxKind.AddHandlerStatement:
                return SyntaxKind.AddAssignmentExpression;
            case VBasic.SyntaxKind.RemoveHandlerStatement:
                return SyntaxKind.SubtractAssignmentExpression;
            default:
                throw new NotImplementedException(node.Kind() + " not implemented!");
        }
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitExpressionStatement(VBSyntax.ExpressionStatementSyntax node)
    {
        if (node.Expression is VBSyntax.InvocationExpressionSyntax invoke && invoke.Expression is VBSyntax.MemberAccessExpressionSyntax access && access.Expression is VBSyntax.MyBaseExpressionSyntax && access.Name.Identifier.ValueText.Equals("Finalize", StringComparison.OrdinalIgnoreCase)) {
            return new SyntaxList<StatementSyntax>();
        }

        return SingleStatement(await node.Expression.AcceptAsync<CSharpSyntaxNode>(_expressionVisitor));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitAssignmentStatement(VBSyntax.AssignmentStatementSyntax node)
    {
        if (node.IsKind(VBasic.SyntaxKind.MidAssignmentStatement) && node.Left is VBSyntax.MidExpressionSyntax mes) {
            return await ConvertMidAssignmentAsync(node, mes);
        }

        var lhs = await node.Left.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        var lOperation = _semanticModel.GetOperation(node.Left);

        // A compound assignment reads the possibly overridden property, but sets the backing field
        var backingProperty = lOperation is IPropertyReferenceOperation { Property: var property } && CommonConversions.IsSetThroughMyClass(property)
            ? ValidSyntaxFactory.IdentifierName(CommonConversions.GetMyClassIdentifier(lhs.GetLastToken()))
            : null;

        var (parameterizedPropertyAccessMethod, _) = await CommonConversions.GetParameterizedPropertyAccessMethodAsync(lOperation);

        // If it's a simple assignment, we can return early as it's already handled by ConvertInvocationExpression
        if (parameterizedPropertyAccessMethod != null && node.IsKind(VBasic.SyntaxKind.SimpleAssignmentStatement)) {
            return SingleStatement(lhs);
        }

        // For compound assignments, we want to expand it to the setter, but parameterizedPropertyAccessMethod above
        // returned 'get_Item' or 'set_Item' depending on operation context.
        // We know for sure the left-hand side is a getter invocation for compound assignments (e.g. this.get_Item(0) += 2),
        // but we need the setter name to build the final expression.
        string setMethodName = null;
        IPropertySymbol setterProperty = null;
        if (lOperation is IPropertyReferenceOperation pro && pro.Arguments.Any() && !Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions.IsDefault(pro.Property)) {
            setterProperty = pro.Property;
            setMethodName = setterProperty.SetMethod?.Name;
        }

        // Anything the left side needs hoisted is evaluated before anything the right side does
        var leftSideHoistIndex = _perScopeState.HoistedNodeCount;
        var rhs = await node.Right.AcceptAsync<ExpressionSyntax>(_expressionVisitor);

        if (node.Left is VBSyntax.IdentifierNameSyntax id &&
            _methodNode is VBSyntax.MethodBlockSyntax mb &&
            HasReturnVariable &&
            id.Identifier.ValueText.Equals(mb.SubOrFunctionStatement.Identifier.ValueText, StringComparison.OrdinalIgnoreCase)) {
            lhs = ReturnVariable;
        }

        var csRight = rhs;
        var readsAndSetsDifferently = setMethodName != null || backingProperty != null;
        rhs = ConvertAssignedValue(node, lhs, csRight, readsAndSetsDifferently, out var kind);
        var isSplitCompound = !node.IsKind(VBasic.SyntaxKind.SimpleAssignmentStatement) && (kind == SyntaxKind.SimpleAssignmentExpression || setMethodName != null);
        if (isSplitCompound && HoistLeftSideOperandsOrNull(node.Left, lhs, leftSideHoistIndex) is { } hoistedLhs) {
            lhs = hoistedLhs;
            rhs = ConvertAssignedValue(node, lhs, csRight, readsAndSetsDifferently, out kind);
        }

        if (setMethodName != null) {
            if (lhs is InvocationExpressionSyntax ies) {
                ExpressionSyntax exprToReplace = ies.Expression;
                if (exprToReplace is MemberAccessExpressionSyntax maes) {
                    var newName = SyntaxFactory.IdentifierName(setMethodName).WithTriviaFrom(maes.Name);
                    var stripThis = maes.Expression is ThisExpressionSyntax
                        && node.Left.SkipIntoParens() is not VBSyntax.MemberAccessExpressionSyntax {
                            Expression: not (VBSyntax.MeExpressionSyntax or VBSyntax.MyClassExpressionSyntax)
                        };
                    exprToReplace = stripThis ? newName.WithTriviaFrom(maes) : maes.WithName(newName);
                } else if (exprToReplace is IdentifierNameSyntax) {
                    exprToReplace = SyntaxFactory.IdentifierName(setMethodName).WithTriviaFrom(exprToReplace);
                }
                var newArgList = CommonConversions.AddSetterValueArgument(ies.ArgumentList, setterProperty, rhs);
                var newLhs = ies.WithExpression(exprToReplace).WithArgumentList(newArgList);
                var postAssign = GetPostAssignmentStatements(node);
                return postAssign.Insert(0, SyntaxFactory.ExpressionStatement(newLhs));
            }
            return SingleStatement(lhs);
        }

        var postAssignment = GetPostAssignmentStatements(node);
        StatementSyntax AssignTo(ExpressionSyntax value) => SyntaxFactory.ExpressionStatement(SyntaxFactory.AssignmentExpression(kind, backingProperty ?? lhs, value));
        if (kind == SyntaxKind.SimpleAssignmentExpression && _writeBackPlacement.IsSimpleTargetReadByWriteBack(node)) {
            return SyntaxFactory.List(_perScopeState.WithWriteBacksBefore(rhs, "ret", () => GetResultTypeSyntax(node.Right), AssignTo).Concat(postAssignment));
        }
        return postAssignment.Insert(0, AssignTo(rhs));
    }

    /// <summary>
    /// VB evaluates the receiver and arguments of a compound assignment's left side once, then the right side.
    /// Split into lhs = lhs op rhs, C# would evaluate them twice, so any that may have side effects (or be changed by the right side) are evaluated into locals first, in VB's order.
    /// Once one is, any before it is too unless it's a local or parameter, since evaluating the later one may change e.g. the field the earlier one reads.
    /// </summary>
    /// <remarks>
    /// A member of a structure (or of a type parameter, which may be one) is changed in its storage, so that storage is broken down the same way rather than copied:
    /// an array element is referred to again through its array and indices in locals, which works whatever the array's runtime type (a ref to an element of a covariant array throws),
    /// and in async methods and iterators. Only storage that can't be broken down is a ref local, and not in a statement with an Await, since one can't be held across it.
    /// </remarks>
    /// <param name="hoistIndex">Where among the statement's hoisted locals these go: before any the right side needs</param>
    /// <returns>Null where the left side can be evaluated twice, e.g. a local, a field of Me, or an array element with local or constant indices</returns>
    private ExpressionSyntax HoistLeftSideOperandsOrNull(VBSyntax.ExpressionSyntax vbLeft, ExpressionSyntax csLeft, int hoistIndex)
    {
        var operands = new List<LeftSideOperand>();
        if (!TryCollectOperands(_semanticModel.GetOperation(vbLeft), csLeft, operands)) return null;

        var lastToHoist = operands.FindLastIndex(o => o.IsStorage || !IsEvaluatedTheSameTwice(o.Operation) && o.Expression is not LiteralExpressionSyntax);
        if (lastToHoist < 0) return null;
        var toHoist = operands.Take(lastToHoist + 1)
            .Where((o, i) => i == lastToHoist || o.IsStorage || !IsStableReference(o.Operation) || IsWrittenByAny(o.Operation, operands.Skip(i + 1), vbLeft))
            .ToArray();
        if (toHoist.Any(o => o.IsStorage) && vbLeft.Parent.DescendantNodes().OfType<VBSyntax.AwaitExpressionSyntax>().Any()) return null;

        var replacements = new Dictionary<SyntaxNode, ExpressionSyntax>();
        foreach (var operand in toHoist) {
            var declaration = operand.IsStorage
                ? new AdditionalDeclaration("receiver", SyntaxFactory.RefExpression(operand.Expression), SyntaxFactory.RefType(ValidSyntaxFactory.VarType))
                : new AdditionalDeclaration(operand.NameBase, operand.Expression, null);
            _perScopeState.HoistAt(hoistIndex++, declaration);
            replacements.Add(operand.Expression, operand.IsStorage
                ? RefLocalReferences.Mark(declaration.IdentifierName, CommonConversions.GetTypeSyntax(operand.Operation.Type))
                : declaration.IdentifierName);
        }
        return csLeft.ReplaceNodes(replacements.Keys, (original, _) => replacements[original]);
    }

    /// <param name="IsStorage">Storage of a structure that can only be referred to again by reference</param>
    private record LeftSideOperand(IOperation Operation, ExpressionSyntax Expression, string NameBase, bool IsStorage = false);

    /// <summary>
    /// The operands VB evaluates to find the storage <paramref name="operation"/> refers to, in VB's order, each paired with the C# expression it became
    /// </summary>
    /// <returns>False where the C# doesn't have the shape the VB does</returns>
    private bool TryCollectOperands(IOperation operation, ExpressionSyntax csExpression, List<LeftSideOperand> operands)
    {
        var cs = csExpression.SkipIntoParens();
        switch (operation) {
            case IArrayElementReferenceOperation element when cs is ElementAccessExpressionSyntax elementAccess && elementAccess.ArgumentList.Arguments.Count == element.Indices.Length:
                operands.Add(new LeftSideOperand(element.ArrayReference, elementAccess.Expression, "receiver"));
                operands.AddRange(element.Indices.Select((index, i) => new LeftSideOperand(index, elementAccess.ArgumentList.Arguments[i].Expression, "index")));
                return true;
            case IFieldReferenceOperation { Field.IsStatic: false } field when cs is MemberAccessExpressionSyntax memberAccess:
                return TryCollectReceiverOperands(field.Instance, memberAccess.Expression, operands);
            case IPropertyReferenceOperation property:
                var (csReceiver, csArguments) = cs switch {
                    ElementAccessExpressionSyntax elementAccess => (elementAccess.Expression, elementAccess.ArgumentList.Arguments),
                    InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax method } invocation => (method.Expression, invocation.ArgumentList.Arguments),
                    InvocationExpressionSyntax invocation => (null, invocation.ArgumentList.Arguments),
                    MemberAccessExpressionSyntax memberAccess => (memberAccess.Expression, default(SeparatedSyntaxList<ArgumentSyntax>)),
                    _ => (null, default)
                };
                // A Shared property's arguments are evaluated all the same, without a receiver (VB doesn't evaluate the instance expression, and C# refers to the type)
                if (csReceiver != null && !property.Property.IsStatic && !TryCollectReceiverOperands(property.Instance, csReceiver, operands)) return false;
                // VB evaluates the arguments in parameter order, whatever order named ones are written in
                foreach (var argument in property.Arguments) {
                    var csArgument = csArguments.Select((a, i) => (Argument: a, Position: i))
                        .FirstOrDefault(a => string.Equals(a.Argument.NameColon?.Name.Identifier.ValueText ?? (a.Position < property.Property.Parameters.Length ? property.Property.Parameters[a.Position].Name : null),
                            argument.Parameter?.Name, StringComparison.OrdinalIgnoreCase)).Argument;
                    if (csArgument != null) operands.Add(new LeftSideOperand(argument.Value, csArgument.Expression, "index"));
                }
                return true;
            case IDynamicMemberReferenceOperation lateBoundMember when cs is MemberAccessExpressionSyntax memberAccess:
                // A late-bound member is accessed through a cast to dynamic: the receiver is what's cast
                var csInstance = memberAccess.Expression.SkipIntoParens() is CastExpressionSyntax { Type: IdentifierNameSyntax { Identifier.ValueText: "dynamic" } } dynamicCast
                    ? dynamicCast.Expression
                    : memberAccess.Expression;
                operands.Add(new LeftSideOperand(lateBoundMember.Instance, csInstance, "receiver"));
                return true;
            default:
                // Nothing to evaluate again, e.g. a local or a Shared member (VB doesn't evaluate the instance expression of one, and C# refers to the type instead)
                return true;
        }
    }

    /// <summary>
    /// An object is referred to by its value; a structure's storage (or a type parameter's, which may be one) is broken down further, so it's changed in place rather than in a copy.
    /// A structure that isn't in storage (e.g. a property's or function's value) is a copy in VB too, so it's referred to by its value as well.
    /// Only storage reached through a ref-returning property (from C#) can't be referred to again but by reference.
    /// </summary>
    private bool TryCollectReceiverOperands(IOperation instance, ExpressionSyntax csInstance, List<LeftSideOperand> operands)
    {
        switch (instance) {
            case null or ILocalReferenceOperation or IParameterReferenceOperation or IInstanceReferenceOperation:
                return true;
            case { Type.IsReferenceType: false } and (IArrayElementReferenceOperation or IFieldReferenceOperation):
                return TryCollectOperands(instance, csInstance, operands);
            case IPropertyReferenceOperation { Property.ReturnsByRef: true, Type.IsReferenceType: false }:
                operands.Add(new LeftSideOperand(instance, csInstance, "receiver", IsStorage: true));
                return true;
            default:
                operands.Add(new LeftSideOperand(instance, csInstance, "receiver"));
                return true;
        }
    }

    /// <summary>
    /// A later operand can change a local or parameter by passing it ByRef, or through a lambda that captures it.
    /// That lambda may have been created earlier and be called by anything the later operand calls, so where it calls anything, any lambda in the method counts,
    /// as does a query, whose clauses are lambdas. A call can also change a Static local by calling the method again.
    /// </summary>
    private bool IsWrittenByAny(IOperation operand, IEnumerable<LeftSideOperand> laterOperands, VBSyntax.ExpressionSyntax vbLeft)
    {
        var symbol = operand switch {
            ILocalReferenceOperation local => (ISymbol)local.Local,
            IParameterReferenceOperation parameter => parameter.Parameter,
            _ => null
        };
        if (symbol == null) return false;
        var laterOperations = laterOperands.Select(o => o.Operation).ToArray();
        return laterOperations.SelectMany(o => o.DescendantsAndSelf()).Any(o =>
                   o is IArgumentOperation { Parameter.RefKind: not RefKind.None } argument && RefersTo(argument.Value, symbol) ||
                   o is IAnonymousFunctionOperation lambda && lambda.Descendants().Any(d => RefersTo(d, symbol)))
               || laterOperations.Any(o => !IsEvaluatedTheSameTwice(o)) && (symbol is ILocalSymbol { IsStatic: true } || _semanticModel.IsCapturedByAnyLambdaInMethod(symbol, vbLeft));

        static bool RefersTo(IOperation operation, ISymbol symbol) =>
            operation is ILocalReferenceOperation local && SymbolEqualityComparer.Default.Equals(local.Local, symbol) ||
            operation is IParameterReferenceOperation parameter && SymbolEqualityComparer.Default.Equals(parameter.Parameter, symbol);
    }

    /// <summary>
    /// Refers to the same object however much else is evaluated in between, unless something changes the local or parameter (see <see cref="IsWrittenByAny"/>)
    /// </summary>
    private static bool IsStableReference(IOperation operation) =>
        operation is null or ILiteralOperation or IInstanceReferenceOperation or ILocalReferenceOperation or IParameterReferenceOperation || operation.ConstantValue.HasValue;

    /// <summary>
    /// Constants, Me, locals and parameters, fields of those, and intrinsic operators on them give the same value when evaluated again with no side effects.
    /// </summary>
    private static bool IsEvaluatedTheSameTwice(IOperation operation) => operation switch {
        null or ILiteralOperation or IInstanceReferenceOperation or ILocalReferenceOperation or IParameterReferenceOperation => true,
        { ConstantValue.HasValue: true } => true,
        IFieldReferenceOperation field => IsEvaluatedTheSameTwice(field.Instance),
        IConversionOperation { OperatorMethod: null } conversion => IsEvaluatedTheSameTwice(conversion.Operand),
        IParenthesizedOperation parenthesized => IsEvaluatedTheSameTwice(parenthesized.Operand),
        IBinaryOperation { OperatorMethod: null } binary => IsEvaluatedTheSameTwice(binary.LeftOperand) && IsEvaluatedTheSameTwice(binary.RightOperand),
        IUnaryOperation { OperatorMethod: null } unary => IsEvaluatedTheSameTwice(unary.Operand),
        _ => false
    };

    /// <summary>
    /// The value to assign, and the C# assignment's kind: a compound assignment may need splitting into lhs = lhs op rhs
    /// </summary>
    private ExpressionSyntax ConvertAssignedValue(VBSyntax.AssignmentStatementSyntax node, ExpressionSyntax lhs, ExpressionSyntax rhs, bool readsAndSetsDifferently, out SyntaxKind kind)
    {
        kind = node.Kind().ConvertToken();

        var lhsTypeInfo = _semanticModel.GetTypeInfo(node.Left);
        var rhsTypeInfo = _semanticModel.GetTypeInfo(node.Right);

        var typeConvertedRhs = node.IsKind(VBasic.SyntaxKind.ExponentiateAssignmentStatement)
            ? CommonConversions.TypeConversionAnalyzer.ConvertToPow(node.Left, lhs, node.Right, rhs, liftedResultType: lhsTypeInfo.Type.IsNullable() ? lhsTypeInfo.Type : null)
            : node.IsKind(VBasic.SyntaxKind.ConcatenateAssignmentStatement) && CommonConversions.TypeConversionAnalyzer.ConvertConcatenatedNullableOrNull(node.Right, rhs) is { } concatenated
                ? concatenated
                : CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Right, rhs);
        if (GetLateBoundOperatorOrNull(node, lhsTypeInfo, rhsTypeInfo) is { } lateBoundOperator) {
            var lateBound = lateBoundOperator.Invoke(_extraUsingDirectives, lhs, rhs);
            var objectType = _semanticModel.Compilation.GetSpecialType(SpecialType.System_Object);
            kind = SyntaxKind.SimpleAssignmentExpression;
            return CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Right, lateBound, forceSourceType: objectType, forceTargetType: lhsTypeInfo.Type);
        }
        return ConvertNonLateBoundCompoundRhs(node, lhs, typeConvertedRhs, lhsTypeInfo, rhsTypeInfo, readsAndSetsDifferently, ref kind);
    }

    /// <summary>
    /// A C# compound operator casts its result back to the left side's type, so it's only split out where the conversion back differs, or for a setter call, which doesn't cast.
    /// </summary>
    private ExpressionSyntax ConvertNonLateBoundCompoundRhs(VBSyntax.AssignmentStatementSyntax node, ExpressionSyntax lhs, ExpressionSyntax typeConvertedRhs, TypeInfo lhsTypeInfo, TypeInfo rhsTypeInfo, bool readsAndSetsDifferently, ref SyntaxKind kind)
    {
        var isShift = node.IsKind(VBasic.SyntaxKind.LeftShiftAssignmentStatement, VBasic.SyntaxKind.RightShiftAssignmentStatement);
        var shiftedType = isShift ? CommonConversions.TypeConversionAnalyzer.GetVbShiftedType(lhsTypeInfo.Type) : null;
        if (isShift) {
            typeConvertedRhs = CommonConversions.TypeConversionAnalyzer.MaskShiftCountIfNeeded(shiftedType, node.Right, typeConvertedRhs);
        }
        // C#'s <<= checks its cast back to a small integer type, whereas VB's never throws
        var isWrappingShift = node.IsKind(VBasic.SyntaxKind.LeftShiftAssignmentStatement) && SmallIntegerOperatorPromotion.GetShiftCountMaskOrNull(shiftedType) != null;

        // Split out compound operator if type conversion needed on result
        if (TypeConversionAnalyzer.GetNonCompoundOrNull(kind) is {} nonCompound) {
                
            // The right operand is converted to the operator's type, except a shift count, which is always Integer, and a Nullable concatenated, which stays as it is (C# concatenates its value or nothing)
            var nonCompoundResultType = shiftedType
                ?? (node.IsKind(VBasic.SyntaxKind.ConcatenateAssignmentStatement) ? _semanticModel.Compilation.GetSpecialType(SpecialType.System_String) : rhsTypeInfo.ConvertedType);
            // Unlike a C# compound operator, a separate operator doesn't cast the promoted int back
            var csNonCompoundResultType = readsAndSetsDifferently ? CommonConversions.TypeConversionAnalyzer.GetCSharpOperatorResultType(nonCompoundResultType) : nonCompoundResultType;
            var nonCompoundLhs = shiftedType != null && !SymbolEqualityComparer.Default.Equals(shiftedType, lhsTypeInfo.Type)
                ? CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Left, lhs, forceTargetType: shiftedType)
                : GetOperatorLeftOperand(node, lhs, lhsTypeInfo.Type, nonCompoundResultType);
            // The simplifier removes these parentheses where the right side doesn't need them, e.g. unlike a conditional
            ExpressionSyntax nonCompoundRhs = SyntaxFactory.BinaryExpression(nonCompound, nonCompoundLhs, typeConvertedRhs.AddParens());
            if (isWrappingShift) {
                nonCompoundRhs = CommonConversions.TypeConversionAnalyzer.CreateWrappingCast(nonCompoundRhs.AddParens(), nonCompoundResultType, node.Right);
                csNonCompoundResultType = nonCompoundResultType;
            }
            var typeConvertedNonCompoundRhs = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Right, nonCompoundRhs, forceSourceType: csNonCompoundResultType, forceTargetType: lhsTypeInfo.Type);
            if (nonCompoundRhs != typeConvertedNonCompoundRhs || readsAndSetsDifferently || isWrappingShift) {
                kind = SyntaxKind.SimpleAssignmentExpression;
                typeConvertedRhs = typeConvertedNonCompoundRhs;
            }
        } else if (node.IsKind(VBasic.SyntaxKind.ExponentiateAssignmentStatement)) {
            // Math.Pow gives a Double, which might need converting back to the left side's type. A Nullable left side's is converted within the lifted operator.
            var powType = lhsTypeInfo.Type.IsNullable() ? lhsTypeInfo.Type : rhsTypeInfo.ConvertedType;
            var typeConvertedNonCompoundRhs = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Right, typeConvertedRhs, forceSourceType: powType, forceTargetType: lhsTypeInfo.Type);
            kind = SyntaxKind.SimpleAssignmentExpression;
            typeConvertedRhs = typeConvertedNonCompoundRhs;
        }

        return typeConvertedRhs;
    }

    /// <summary>
    /// VB converts the left operand to the operator's type, as for x = x op y, e.g. a Single to Long for \, which C#'s / would otherwise divide fractionally.
    /// An enum is left as it is for + or - of an integer its underlying type holds, which C# has on enums, but not for other operators (e.g. *), which C# doesn't (CS0019).
    /// </summary>
    private ExpressionSyntax GetOperatorLeftOperand(VBSyntax.AssignmentStatementSyntax node, ExpressionSyntax lhs, ITypeSymbol lhsType, ITypeSymbol operandType)
    {
        if (operandType == null || SymbolEqualityComparer.Default.Equals(operandType, lhsType) || IsEnumPlusOrMinusInteger(node, lhsType)) return lhs;
        // & converts a Nullable's Nothing to an empty string, rather than taking its value and throwing as CStr does
        if (node.IsKind(VBasic.SyntaxKind.ConcatenateAssignmentStatement) && lhsType.IsNullable()) {
            var objectType = _semanticModel.Compilation.GetSpecialType(SpecialType.System_Object);
            var boxed = ValidSyntaxFactory.CastExpression(CommonConversions.GetTypeSyntax(objectType), lhs.AddParens());
            return CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Left, boxed, forceSourceType: objectType, forceTargetType: operandType);
        }
        return CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Left, lhs, forceTargetType: operandType);
    }

    private bool IsEnumPlusOrMinusInteger(VBSyntax.AssignmentStatementSyntax node, ITypeSymbol lhsType)
    {
        if ((lhsType.GetNullableUnderlyingType() ?? lhsType) is not INamedTypeSymbol { EnumUnderlyingType: { } underlyingType }
            || !node.IsKind(VBasic.SyntaxKind.AddAssignmentStatement, VBasic.SyntaxKind.SubtractAssignmentStatement)
            || _semanticModel.GetTypeInfo(node.Right) is not { Type: { } rhsType, ConvertedType: { } operandType }) return false;
        var rhsValueType = rhsType.GetNullableUnderlyingType() ?? rhsType;
        // The right operand is converted to the operator's type, e.g. Decimal for a ULong enum plus an Integer
        var operandValueType = operandType.GetNullableUnderlyingType() ?? operandType;
        if (!rhsValueType.IsIntegralType() || rhsValueType.IsEnumType() || !operandValueType.IsIntegralType()) return false;
        // C# converts an integer type that widens implicitly, and an int constant that fits
        return _semanticModel.Compilation.ClassifyCommonConversion(operandValueType, underlyingType).IsImplicit
            || operandValueType.SpecialType == SpecialType.System_Int32 && _semanticModel.GetConstantValue(node.Right) is { HasValue: true, Value: { } value }
               && FitsIn(System.Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture), underlyingType.SpecialType);
    }

    internal static bool FitsIn(decimal value, SpecialType integralType) => integralType switch {
        SpecialType.System_Byte => value is >= byte.MinValue and <= byte.MaxValue,
        SpecialType.System_SByte => value is >= sbyte.MinValue and <= sbyte.MaxValue,
        SpecialType.System_Int16 => value is >= short.MinValue and <= short.MaxValue,
        SpecialType.System_UInt16 => value is >= ushort.MinValue and <= ushort.MaxValue,
        SpecialType.System_Int32 => value is >= int.MinValue and <= int.MaxValue,
        SpecialType.System_UInt32 => value is >= uint.MinValue and <= uint.MaxValue,
        SpecialType.System_Int64 => value is >= long.MinValue and <= long.MaxValue,
        SpecialType.System_UInt64 => value is >= ulong.MinValue and <= ulong.MaxValue,
        _ => false
    };

    /// <summary>
    /// With an Object operand, VB binds the operator at runtime (like Operators.LeftShiftObject for b &lt;&lt; o), which C# has no compound operator for.
    /// Keyed on the VB statement, since e.g. &amp;= and += both become C#'s +=, and /= and \= both become /=.
    /// </summary>
    /// <summary>
    /// VB binds the operator late where its operands are Object, but a constant Nothing is just Nothing whatever its type (e.g. DirectCast(Nothing, Object)),
    /// so the operator is bound to the other operand's type. The bound operation says which: it operates on Object only when bound late.
    /// </summary>
    /// <remarks>
    /// The one exception is / of an Object Nothing into an integer: it gives the same Double, and the late-bound result's conversion back keeps VB's overflow check
    /// (dividing by zero gives Infinity, which VB can't convert), which the typed path's cast doesn't
    /// </remarks>
    private bool IsBoundLate(VBSyntax.AssignmentStatementSyntax node, TypeInfo lhsTypeInfo, TypeInfo rhsTypeInfo) =>
        (lhsTypeInfo.Type?.SpecialType == SpecialType.System_Object || rhsTypeInfo.Type?.SpecialType == SpecialType.System_Object) && _semanticModel.GetOperation(node) switch {
            IExpressionStatementOperation { Operation: ICompoundAssignmentOperation compound } => IsOnObject(compound),
            ICompoundAssignmentOperation compound => IsOnObject(compound),
            _ => lhsTypeInfo.Type?.SpecialType == SpecialType.System_Object || rhsTypeInfo.Type?.SpecialType == SpecialType.System_Object
        } || node.IsKind(VBasic.SyntaxKind.DivideAssignmentStatement) && rhsTypeInfo.Type?.SpecialType == SpecialType.System_Object
             && (lhsTypeInfo.Type.IsIntegralType() || lhsTypeInfo.Type.IsEnumType());

    private static bool IsOnObject(ICompoundAssignmentOperation compound) => compound.OperatorMethod == null && compound.Value.Type?.SpecialType == SpecialType.System_Object;

    private KnownMethod? GetLateBoundOperatorOrNull(VBSyntax.AssignmentStatementSyntax node, TypeInfo lhsTypeInfo, TypeInfo rhsTypeInfo)
    {
        if (!IsBoundLate(node, lhsTypeInfo, rhsTypeInfo)) return null;
        string methodName = node.Kind() switch {
            VBasic.SyntaxKind.AddAssignmentStatement => "AddObject",
            VBasic.SyntaxKind.SubtractAssignmentStatement => "SubtractObject",
            VBasic.SyntaxKind.MultiplyAssignmentStatement => "MultiplyObject",
            VBasic.SyntaxKind.DivideAssignmentStatement => "DivideObject",
            VBasic.SyntaxKind.IntegerDivideAssignmentStatement => "IntDivideObject",
            VBasic.SyntaxKind.ExponentiateAssignmentStatement => "ExponentObject",
            VBasic.SyntaxKind.ConcatenateAssignmentStatement => "ConcatenateObject",
            VBasic.SyntaxKind.LeftShiftAssignmentStatement => "LeftShiftObject",
            VBasic.SyntaxKind.RightShiftAssignmentStatement => "RightShiftObject",
            _ => null
        };
        return methodName == null ? null : new KnownMethod("Microsoft.VisualBasic.CompilerServices", "Operators", methodName);
    }

    private async Task<SyntaxList<StatementSyntax>> ConvertMidAssignmentAsync(VBSyntax.AssignmentStatementSyntax node, VBSyntax.MidExpressionSyntax mes)
    {
        _extraUsingDirectives.Add("Microsoft.VisualBasic.CompilerServices");
        var midFunction = ValidSyntaxFactory.MemberAccess("StringType", "MidStmtStr");
        var midArgList = await mes.ArgumentList.AcceptAsync<ArgumentListSyntax>(_expressionVisitor);
        var (reusable, statements, _) = await GetExpressionWithoutSideEffectsAsync(node.Right, "midTmp");
        if (midArgList.Arguments.Count == 2) {
            var length = ValidSyntaxFactory.MemberAccess(reusable, "Length");
            midArgList = midArgList.AddArguments(SyntaxFactory.Argument(length));
        }
        midArgList = midArgList.AddArguments(SyntaxFactory.Argument(reusable));
        var invokeMid = SyntaxFactory.InvocationExpression(midFunction, midArgList);
        return statements.Add(SyntaxFactory.ExpressionStatement(invokeMid));
    }

    /// <remarks>
    /// <see cref="CommonConversions.ConvertIdentifier"/> ensures we convert the property access to a field access
    /// </remarks>
    private SyntaxList<StatementSyntax> GetPostAssignmentStatements(VBSyntax.AssignmentStatementSyntax node)
    {
        var potentialPropertySymbol = _semanticModel.GetSymbolInfo(node.Left).ExtractBestMatch<ISymbol>();
        return GetPostAssignmentStatements(node, potentialPropertySymbol);
    }

    /// <summary>
    /// Make winforms designer work: https://github.com/icsharpcode/CodeConverter/issues/321
    /// </summary>
    public SyntaxList<StatementSyntax> GetPostAssignmentStatements(Microsoft.CodeAnalysis.VisualBasic.Syntax.AssignmentStatementSyntax node, ISymbol potentialPropertySymbol)
    {
        if (CommonConversions.WinformsConversions.MayNeedToInlinePropertyAccess(node, potentialPropertySymbol)) {
            return _handledEventsAnalysis.GetPostAssignmentStatements(potentialPropertySymbol);
        }

        return SyntaxFactory.List<StatementSyntax>();
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitEraseStatement(VBSyntax.EraseStatementSyntax node)
    {
        var eraseStatements = await node.Expressions.SelectAsync<VBSyntax.ExpressionSyntax, StatementSyntax>(async arrayExpression => {
            var lhs = await arrayExpression.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
            var rhs = SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression);
            var assignmentExpressionSyntax =
                SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, lhs,
                    rhs);
            return SyntaxFactory.ExpressionStatement(assignmentExpressionSyntax);
        });
        return SyntaxFactory.List(eraseStatements);
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitReDimStatement(VBSyntax.ReDimStatementSyntax node)
    {
        return SyntaxFactory.List(await node.Clauses.SelectManyAsync(async arrayExpression => (IEnumerable<StatementSyntax>) await ConvertRedimClauseAsync(arrayExpression)));
    }

    /// <remarks>
    /// RedimClauseSyntax isn't an executable statement, therefore this isn't a "Visit" method.
    /// Since it returns multiple statements it's easiest for it to be here in the current architecture.
    /// </remarks>
    private async Task<SyntaxList<StatementSyntax>> ConvertRedimClauseAsync(VBSyntax.RedimClauseSyntax node)
    {
        bool preserve = node.Parent is VBSyntax.ReDimStatementSyntax rdss && rdss.PreserveKeyword.IsKind(VBasic.SyntaxKind.PreserveKeyword);

        var csTargetArrayExpression = await node.Expression.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        var convertedBounds = (await CommonConversions.ConvertArrayBoundsAsync(node.ArrayBounds)).Sizes.ToList();
        if (preserve && convertedBounds.Count == 1) {
            bool isProperty = _semanticModel.GetSymbolInfo(node.Expression).Symbol?.IsKind(SymbolKind.Property) == true;
            var arrayToResize = isProperty ? CreateLocalVariableWithUniqueName(node.Expression, "arg" + csTargetArrayExpression.ToString().Split('.').Last(), csTargetArrayExpression) : default;
            var resizeArg = isProperty ? (ExpressionSyntax)arrayToResize.Reference : csTargetArrayExpression;

            var argumentList = new[] { resizeArg, convertedBounds.Single() }.CreateCsArgList(SyntaxKind.RefKeyword);
            var arrayResize = SyntaxFactory.InvocationExpression(ValidSyntaxFactory.MemberAccess(nameof(Array), nameof(Array.Resize)), argumentList);

            if (isProperty) {
                var assignment = SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, csTargetArrayExpression, arrayToResize.Reference);
                return SyntaxFactory.List(new StatementSyntax[] { arrayToResize.Declaration, SyntaxFactory.ExpressionStatement(arrayResize), SyntaxFactory.ExpressionStatement(assignment) });
            }

            return SingleStatement(arrayResize);
        }
        var newArrayAssignment = CreateNewArrayAssignment(node.Expression, csTargetArrayExpression, convertedBounds);
        if (!preserve) return SingleStatement(newArrayAssignment);

        var lastIdentifierText = node.Expression.DescendantNodesAndSelf().OfType<VBSyntax.IdentifierNameSyntax>().Last().Identifier.Text;
        string variableNameBase = "old" + lastIdentifierText.ToPascalCase();
        var expr = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Expression, csTargetArrayExpression);
        var (stmt, oldTargetExpression) = CreateLocalVariableWithUniqueName(node.Expression, variableNameBase, expr);
            
        var arrayCopyIfNotNull = CreateConditionalArrayCopy(node, oldTargetExpression, csTargetArrayExpression, convertedBounds);

        return SyntaxFactory.List(new[] { stmt, newArrayAssignment, arrayCopyIfNotNull});
    }

    /// <summary>
    /// Cut down version of Microsoft.VisualBasic.CompilerServices.Utils.CopyArray
    /// </summary>
    private IfStatementSyntax CreateConditionalArrayCopy(VBasic.VisualBasicSyntaxNode originalVbNode,
        IdentifierNameSyntax sourceArrayExpression,
        ExpressionSyntax targetArrayExpression,
        List<ExpressionSyntax> convertedBounds)
    {
        var sourceLength = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, sourceArrayExpression, ValidSyntaxFactory.IdentifierName("Length"));
        var arrayCopyStatement = convertedBounds.Count == 1
            ? CreateArrayCopyWithMinOfLengths(sourceArrayExpression, sourceLength, targetArrayExpression, convertedBounds.Single())
            : CreateArrayCopy(originalVbNode, sourceArrayExpression, sourceLength, targetArrayExpression, convertedBounds);

        var oldTargetNotEqualToNull = CommonConversions.NotNothingComparison(sourceArrayExpression, true);
        return SyntaxFactory.IfStatement(oldTargetNotEqualToNull, arrayCopyStatement);
    }

    /// <summary>
    /// Array copy for multiple array dimensions represented by <paramref name="convertedBounds"/>
    /// </summary>
    /// <remarks>
    /// Exception cases will sometimes silently succeed in the converted code,
    ///  but existing VB code relying on the exception thrown from a multidimensional redim preserve on
    ///  different rank arrays is hopefully rare enough that it's worth saving a few lines of code
    /// </remarks>
    private StatementSyntax CreateArrayCopy(VBasic.VisualBasicSyntaxNode originalVbNode,
        IdentifierNameSyntax sourceArrayExpression,
        MemberAccessExpressionSyntax sourceLength,
        ExpressionSyntax targetArrayExpression, ICollection convertedBounds)
    {
        var lastSourceLengthArgs = ExpressionSyntaxExtensions.CreateArgList(CommonConversions.Literal(convertedBounds.Count - 1));
        var sourceLastRankLength = SyntaxFactory.InvocationExpression(
            SyntaxFactory.ParseExpression($"{sourceArrayExpression.Identifier}.GetLength"), lastSourceLengthArgs);
        var targetLastRankLength =
            SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression($"{targetArrayExpression}.GetLength"),
                lastSourceLengthArgs);
        var length = SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression("Math.Min"), ExpressionSyntaxExtensions.CreateArgList(sourceLastRankLength, targetLastRankLength));

        var loopVariableName = GetUniqueVariableNameInScope(originalVbNode, "i");
        var loopVariableIdentifier = ValidSyntaxFactory.IdentifierName(loopVariableName);
        var sourceStartForThisIteration =
            SyntaxFactory.BinaryExpression(SyntaxKind.MultiplyExpression, loopVariableIdentifier, sourceLastRankLength);
        var targetStartForThisIteration =
            SyntaxFactory.BinaryExpression(SyntaxKind.MultiplyExpression, loopVariableIdentifier, targetLastRankLength);

        var arrayCopy = CreateArrayCopyWithStartingPoints(sourceArrayExpression, sourceStartForThisIteration, targetArrayExpression,
            targetStartForThisIteration, length);

        var sourceArrayCount = SyntaxFactory.BinaryExpression(SyntaxKind.SubtractExpression,
            SyntaxFactory.BinaryExpression(SyntaxKind.DivideExpression, sourceLength, sourceLastRankLength), CommonConversions.Literal(1));

        return CreateForZeroToValueLoop(loopVariableIdentifier, arrayCopy, sourceArrayCount);
    }

    private static ForStatementSyntax CreateForZeroToValueLoop(SimpleNameSyntax loopVariableIdentifier, StatementSyntax loopStatement, ExpressionSyntax inclusiveLoopUpperBound)
    {
        var loopVariableAssignment = CommonConversions.CreateVariableDeclarationAndAssignment(loopVariableIdentifier.Identifier.Text, CommonConversions.Literal(0));
        var lessThanSourceBounds = SyntaxFactory.BinaryExpression(SyntaxKind.LessThanOrEqualExpression,
            loopVariableIdentifier, inclusiveLoopUpperBound);
        var incrementors = SyntaxFactory.SingletonSeparatedList<ExpressionSyntax>(
            SyntaxFactory.PrefixUnaryExpression(SyntaxKind.PreIncrementExpression, loopVariableIdentifier));
        var forStatementSyntax = SyntaxFactory.ForStatement(loopVariableAssignment,
            SyntaxFactory.SeparatedList<ExpressionSyntax>(),
            lessThanSourceBounds, incrementors, loopStatement);
        return forStatementSyntax;
    }

    private static ExpressionStatementSyntax CreateArrayCopyWithMinOfLengths(
        IdentifierNameSyntax sourceExpression, ExpressionSyntax sourceLength,
        ExpressionSyntax targetExpression, ExpressionSyntax targetLength)
    {
        var minLength = SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression("Math.Min"), ExpressionSyntaxExtensions.CreateArgList(targetLength, sourceLength));
        var copyArgList = ExpressionSyntaxExtensions.CreateArgList(sourceExpression, targetExpression, minLength);
        var arrayCopy = SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression("Array.Copy"), copyArgList);
        return SyntaxFactory.ExpressionStatement(arrayCopy);
    }

    private static ExpressionStatementSyntax CreateArrayCopyWithStartingPoints(
        IdentifierNameSyntax sourceExpression, ExpressionSyntax sourceStart,
        ExpressionSyntax targetExpression, ExpressionSyntax targetStart, ExpressionSyntax length)
    {
        var copyArgList = ExpressionSyntaxExtensions.CreateArgList(sourceExpression, sourceStart, targetExpression, targetStart, length);
        var arrayCopy = SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression("Array.Copy"), copyArgList);
        return SyntaxFactory.ExpressionStatement(arrayCopy);
    }

    private ExpressionStatementSyntax CreateNewArrayAssignment(VBSyntax.ExpressionSyntax vbArrayExpression,
        ExpressionSyntax csArrayExpression, List<ExpressionSyntax> convertedBounds)
    {
        var convertedType = (IArrayTypeSymbol) _semanticModel.GetTypeInfo(vbArrayExpression).ConvertedType;
        var arrayRankSpecifierSyntax = SyntaxFactory.ArrayRankSpecifier(SyntaxFactory.SeparatedList(convertedBounds));
        var rankSpecifiers = SyntaxFactory.SingletonList(arrayRankSpecifierSyntax);
        while (convertedType.ElementType is IArrayTypeSymbol ats) {
            convertedType = ats;
            rankSpecifiers = rankSpecifiers.Add(SyntaxFactory.ArrayRankSpecifier(SyntaxFactory.SingletonSeparatedList<ExpressionSyntax>(SyntaxFactory.OmittedArraySizeExpression())));
        };
        var typeSyntax = CommonConversions.GetTypeSyntax(convertedType.ElementType);
        var arrayCreation =
            SyntaxFactory.ArrayCreationExpression(SyntaxFactory.ArrayType(typeSyntax, rankSpecifiers));
        var assignmentExpressionSyntax =
            SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, csArrayExpression, arrayCreation);
        var newArrayAssignment = SyntaxFactory.ExpressionStatement(assignmentExpressionSyntax);
        return newArrayAssignment;
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitThrowStatement(VBSyntax.ThrowStatementSyntax node)
    {
        var csExpression = await node.Expression.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        return WithWriteBacksBeforeJump(node.Expression, csExpression, "ex", SyntaxFactory.ThrowStatement);
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitReturnStatement(VBSyntax.ReturnStatementSyntax node)
    {
        if (IsIterator)
            return SingleStatement(SyntaxFactory.YieldStatement(SyntaxKind.YieldBreakStatement));

        var csExpression = await node.Expression.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        csExpression = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(node.Expression, csExpression);
        return WithWriteBacksBeforeJump(node.Expression, csExpression, "ret", SyntaxFactory.ReturnStatement);
    }

    /// <summary>
    /// Write-backs are normally emitted after the converted statement, which after a jump would be unreachable (or, for yield, delayed until the consumer resumes).
    /// </summary>
    private SyntaxList<StatementSyntax> WithWriteBacksBeforeJump(VBSyntax.ExpressionSyntax vbExpression, ExpressionSyntax csExpression, string resultPrefix,
        Func<ExpressionSyntax, StatementSyntax> createJump)
    {
        if (csExpression is null) return SingleStatement(createJump(null));
        return SyntaxFactory.List(_perScopeState.WithWriteBacksBefore(csExpression, resultPrefix, () => GetResultTypeSyntax(vbExpression), createJump));
    }

    /// <summary>
    /// <c>var</c> is only safe when the expression's own type is the one the jump needs: e.g. Nothing or a lambda has no natural type in C#.
    /// </summary>
    private TypeSyntax GetResultTypeSyntax(VBSyntax.ExpressionSyntax vbExpression)
    {
        var typeInfo = _semanticModel.GetTypeInfo(vbExpression);
        var isNaturalType = typeInfo.Type is { } type && SymbolEqualityComparer.Default.Equals(type, typeInfo.ConvertedType);
        return CommonConversions.GetTypeSyntax(typeInfo.ConvertedType, useImplicitType: isNaturalType);
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitContinueStatement(VBSyntax.ContinueStatementSyntax node)
    {
        var vbBlockKeywordKind = VBasic.VisualBasicExtensions.Kind(node.BlockKeyword);
        return SyntaxFactory.List(_perScopeState.ConvertContinue(vbBlockKeywordKind));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitYieldStatement(VBSyntax.YieldStatementSyntax node)
    {
        var csExpression = await node.Expression.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        return WithWriteBacksBeforeJump(node.Expression, csExpression, "ret", e => SyntaxFactory.YieldStatement(SyntaxKind.YieldReturnStatement, e));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitExitStatement(VBSyntax.ExitStatementSyntax node)
    {
        var vbBlockKeywordKind = VBasic.VisualBasicExtensions.Kind(node.BlockKeyword);
        switch (vbBlockKeywordKind) {
            case VBasic.SyntaxKind.SubKeyword:
            case VBasic.SyntaxKind.PropertyKeyword when node.GetAncestor<VBSyntax.AccessorBlockSyntax>()?.IsKind(VBasic.SyntaxKind.GetAccessorBlock) != true:
                return SingleStatement(SyntaxFactory.ReturnStatement());
            case VBasic.SyntaxKind.FunctionKeyword:
            case VBasic.SyntaxKind.PropertyKeyword when node.GetAncestor<VBSyntax.AccessorBlockSyntax>()?.IsKind(VBasic.SyntaxKind.GetAccessorBlock) == true:
                return SingleStatement(CreateMethodExitStatement(node));
            default:
                return SyntaxFactory.List(_perScopeState.ConvertExit(vbBlockKeywordKind));
        }
    }

    /// <summary>
    /// What leaving the method containing <paramref name="node"/> without a <c>Return</c> statement does: for a function, return its return variable or the default value.
    /// </summary>
    public StatementSyntax CreateMethodExitStatement(VBasic.VisualBasicSyntaxNode node)
    {
        VBasic.VisualBasicSyntaxNode typeContainer = node.GetAncestor<VBSyntax.LambdaExpressionSyntax>()
                                                     ?? (VBasic.VisualBasicSyntaxNode)node.GetAncestor<VBSyntax.MethodBlockSyntax>()
                                                     ?? node.GetAncestor<VBSyntax.AccessorBlockSyntax>();
        var enclosingMethodInfo = typeContainer switch {
            VBSyntax.LambdaExpressionSyntax e => _semanticModel.GetSymbolInfo(e).Symbol,
            VBSyntax.MethodBlockSyntax e => _semanticModel.GetDeclaredSymbol(e.SubOrFunctionStatement),
            VBSyntax.AccessorBlockSyntax e => _semanticModel.GetDeclaredSymbol(e.AccessorStatement),
            _ => null
        } as IMethodSymbol;

        if (IsIterator) return SyntaxFactory.YieldStatement(SyntaxKind.YieldBreakStatement);

        if (!enclosingMethodInfo.ReturnsVoidOrAsyncTask()) {
            ExpressionSyntax expr = HasReturnVariable ? ReturnVariable : SyntaxFactory.LiteralExpression(SyntaxKind.DefaultLiteralExpression);
            return SyntaxFactory.ReturnStatement(expr);
        }

        return SyntaxFactory.ReturnStatement();
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitRaiseEventStatement(VBSyntax.RaiseEventStatementSyntax node)
    {
        var argumentListSyntax = await node.ArgumentList.AcceptAsync<ArgumentListSyntax>(_expressionVisitor) ?? SyntaxFactory.ArgumentList();

        var symbolInfo = _semanticModel.GetSymbolInfo(node.Name).ExtractBestMatch<IEventSymbol>();
        if (symbolInfo?.RaiseMethod != null) {
            return SingleStatement(SyntaxFactory.InvocationExpression(
                ValidSyntaxFactory.IdentifierName($"On{symbolInfo.Name}"),
                argumentListSyntax));
        }

        var memberBindingExpressionSyntax = SyntaxFactory.MemberBindingExpression(ValidSyntaxFactory.IdentifierName("Invoke"));
        var conditionalAccessExpressionSyntax = SyntaxFactory.ConditionalAccessExpression(
            await node.Name.AcceptAsync<NameSyntax>(_expressionVisitor),
            SyntaxFactory.InvocationExpression(memberBindingExpressionSyntax, argumentListSyntax)
        );
        return SingleStatement(
            conditionalAccessExpressionSyntax
        );
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitSingleLineIfStatement(VBSyntax.SingleLineIfStatementSyntax node)
    {
        var condition = await ConvertConditionAsync(node.Condition);
        var block = SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements));
        ElseClauseSyntax elseClause = null;

        if (node.ElseClause != null) {
            var elseBlock = SyntaxFactory.Block(await ConvertStatementsAsync(node.ElseClause.Statements));
            elseClause = SyntaxFactory.ElseClause(elseBlock.UnpackNonNestedBlock());
        }
        return SingleStatement(SyntaxFactory.IfStatement(condition, block.UnpackNonNestedBlock(), elseClause));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitMultiLineIfBlock(VBSyntax.MultiLineIfBlockSyntax node)
    {
        var condition = await ConvertConditionAsync(node.IfStatement.Condition);
        var block = SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements));

        var elseClause = await ConvertElseClauseAsync(node.ElseBlock);
        elseClause = elseClause.WithVbSourceMappingFrom(node.ElseBlock); //Special case where explicit mapping is needed since block becomes clause so cannot be easily visited

        var elseIfBlocks = await node.ElseIfBlocks.SelectAsync(async elseIf => await ConvertElseIfAsync(elseIf));
        foreach (var elseIf in Enumerable.Reverse(elseIfBlocks)) {
            var ifStmt = SyntaxFactory.IfStatement(elseIf.ElseIfCondition, elseIf.ElseBlock, elseClause);
            elseClause = SyntaxFactory.ElseClause(ifStmt);
        }

        return SingleStatement(SyntaxFactory.IfStatement(condition, block, elseClause));
    }

    private async Task<(ExpressionSyntax ElseIfCondition, BlockSyntax ElseBlock)> ConvertElseIfAsync(VBSyntax.ElseIfBlockSyntax elseIf)
    {
        var elseBlock = SyntaxFactory.Block(await ConvertStatementsAsync(elseIf.Statements));
        var elseIfCondition = await ConvertConditionAsync(elseIf.ElseIfStatement.Condition);
        return (elseIfCondition, elseBlock);
    }

    /// <summary>
    /// VB converts a condition to Boolean (e.g. Nothing to False), whereas C# requires it to already be bool
    /// </summary>
    private async Task<ExpressionSyntax> ConvertConditionAsync(VBSyntax.ExpressionSyntax vbCondition)
    {
        var condition = await vbCondition.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        return CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(vbCondition, condition, forceTargetType: CommonConversions.KnownTypes.Boolean);
    }

    private async Task<ElseClauseSyntax> ConvertElseClauseAsync(VBSyntax.ElseBlockSyntax elseBlock)
    {
        if (elseBlock == null) return null;

        var csStatements = await ConvertStatementsAsync(elseBlock.Statements);
        if (csStatements.TryUnpackSingleStatement(out var stmt) && stmt.IsKind(SyntaxKind.IfStatement)) {
            // so that you get a neat "else if" at the end
            return SyntaxFactory.ElseClause(stmt);
        }

        return SyntaxFactory.ElseClause(SyntaxFactory.Block(csStatements));
    }

    private async Task<StatementSyntax[]> ConvertStatementsAsync(SyntaxList<VBSyntax.StatementSyntax> statementSyntaxs)
    {
        return await statementSyntaxs.SelectManyAsync(async s => (IEnumerable<StatementSyntax>)await s.Accept(CommentConvertingVisitor));
    }

    /// <summary>
    /// See https://docs.microsoft.com/en-us/dotnet/visual-basic/language-reference/statements/for-next-statement#BKMK_Counter
    /// </summary>
    public override async Task<SyntaxList<StatementSyntax>> VisitForBlock(VBSyntax.ForBlockSyntax node)
    {
        var stmt = node.ForStatement;
        VariableDeclarationSyntax declaration = null;
        ExpressionSyntax id;
        var controlVarSymbol  = _semanticModel.GetSymbolInfo(stmt.ControlVariable).Symbol ?? (_semanticModel.GetOperation(stmt.ControlVariable) as IVariableDeclaratorOperation)?.Symbol;
            
        // If missing semantic info, the compiler just guesses object, let's try to improve on that guess:
        var controlVarType = controlVarSymbol?.GetSymbolType().Yield().Concat(
            new SyntaxNode[] {stmt.ControlVariable, stmt.FromValue, stmt.ToValue, stmt.StepClause?.StepValue}
                .Select(exp => _semanticModel.GetTypeInfo(exp).Type)
        ).FirstOrDefault(t => t != null && t.SpecialType != SpecialType.System_Object);
        var startValue = await stmt.FromValue.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        startValue = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(stmt.FromValue, startValue?.SkipIntoParens(), forceTargetType: controlVarType);
            
        var initializers = new List<ExpressionSyntax>();
        var controlVarTypeSyntax = CommonConversions.GetTypeSyntax(controlVarType);
        if (stmt.ControlVariable is VBSyntax.VariableDeclaratorSyntax v) {
            declaration = (await SplitVariableDeclarationsAsync(v)).Variables.Single().Decl;
            declaration = declaration.WithVariables(SyntaxFactory.SingletonSeparatedList(declaration.Variables[0].WithInitializer(SyntaxFactory.EqualsValueClause(startValue))));
            id = ValidSyntaxFactory.IdentifierName(declaration.Variables[0].Identifier);
        } else {
            id = await stmt.ControlVariable.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
                
            if (controlVarSymbol != null && controlVarSymbol.DeclaringSyntaxReferences.Any(r => r.Span.OverlapsWith(stmt.ControlVariable.Span))) {
                declaration = CommonConversions.CreateVariableDeclarationAndAssignment(controlVarSymbol.Name, startValue, controlVarTypeSyntax);
            } else {
                startValue = SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, id, startValue);
                initializers.Add(startValue);
            }
        }

           
        var preLoopStatements = new List<StatementSyntax>();
        var csToValue = await stmt.ToValue.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        csToValue = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(stmt.ToValue, csToValue?.SkipIntoParens(), forceTargetType: controlVarType);

        // In Visual Basic, the From, To and Step expressions are evaluated once, in that order, before the control variable is assigned, but in C# To and Step are evaluated for every iteration.
        // Any that isn't a constant is extracted as a variable: in the loop's declaration where it has the control variable's type, else before the loop.
        // Then From goes ahead of them where it must be evaluated first, as a variable where they read the control variable or it's declared by the loop.
        var csStepValue = await ConvertStepValueAsync(stmt, controlVarType);
        var stepNeedsVariable = csStepValue != null && !_semanticModel.GetConstantValue(stmt.StepClause.StepValue).HasValue
            && !(IsBareOrCheaplyConverted(stmt.StepClause.StepValue, csStepValue, GetCsStepType(controlVarType)) && IsLocalUnchangedByLoop(stmt.StepClause.StepValue, node, controlVarSymbol));
        // Evaluating the step could change what To reads
        var toNeedsVariable = !_semanticModel.GetConstantValue(stmt.ToValue).HasValue && (stepNeedsVariable || !IsToUnchangedByLoop(node, csToValue, controlVarType, controlVarSymbol, declaration != null));
        var fitsDeclaration = declaration != null && !initializers.Any() && (!stepNeedsVariable || SymbolEqualityComparer.Default.Equals(GetCsStepType(controlVarType), controlVarType));
        var extracted = new[] { toNeedsVariable ? stmt.ToValue : null, stepNeedsVariable ? stmt.StepClause.StepValue : null }.Where(e => e != null).ToArray();
        if (!fitsDeclaration && extracted.Any() && !_semanticModel.GetConstantValue(stmt.FromValue).HasValue) {
            // To and Step may read an outside control variable if they name it, or if it's e.g. a field or captured local that what they call could read
            var readsControlVariable = initializers.Any() && (GetUnaliasedLocalOrNull((VBSyntax.ExpressionSyntax)stmt.ControlVariable) == null || extracted.Any(e => RefersTo(e, controlVarSymbol)));
            var mustBeEvaluatedFirst = !IsEvaluatedTheSameTwice(_semanticModel.GetOperation(stmt.FromValue))
                || extracted.Any(e => !IsEvaluatedTheSameTwice(_semanticModel.GetOperation(e))) && !IsUnchangedBy(stmt.FromValue, extracted);
            // Assigned ahead of To and Step, it would keep From's value where they throw, which VB doesn't assign, so only where nothing can see that:
            // the exception leaves the method unless the loop is within a Try or the method has On Error, and then the variable must be read outside the loop
            readsControlVariable |= mustBeEvaluatedFirst && initializers.Any() && extracted.Any(MayThrow) && IsSeenAfterAnException(node, controlVarSymbol);
            if (initializers.Any() && mustBeEvaluatedFirst && !readsControlVariable) {
                preLoopStatements.AddRange(initializers.Select(SyntaxFactory.ExpressionStatement));
                initializers.Clear();
            } else if (readsControlVariable || mustBeEvaluatedFirst) {
                var loopFromVariableName = GetUniqueVariableNameInScope(node, "loopFrom");
                var loopFrom = ValidSyntaxFactory.IdentifierName(loopFromVariableName);
                if (initializers.Any()) {
                    var assignment = (AssignmentExpressionSyntax)initializers[0];
                    preLoopStatements.Add(SyntaxFactory.LocalDeclarationStatement(CommonConversions.CreateVariableDeclarationAndAssignment(loopFromVariableName, assignment.Right)));
                    initializers[0] = assignment.WithRight(loopFrom);
                } else {
                    var fromVariable = declaration.Variables[0];
                    preLoopStatements.Add(SyntaxFactory.LocalDeclarationStatement(CommonConversions.CreateVariableDeclarationAndAssignment(loopFromVariableName, fromVariable.Initializer.Value)));
                    declaration = declaration.WithVariables(SyntaxFactory.SingletonSeparatedList(fromVariable.WithInitializer(SyntaxFactory.EqualsValueClause(loopFrom))));
                }
            }
        }
        ExpressionSyntax ExtractVariable(string nameBase, ExpressionSyntax value)
        {
            var variableName = GetUniqueVariableNameInScope(node, nameBase);
            if (fitsDeclaration) {
                declaration = declaration.AddVariables(CommonConversions.CreateVariableDeclarator(variableName, value)).WithType(controlVarTypeSyntax);
            } else {
                // Does not do anything about porting newline trivia upwards to maintain spacing above the loop
                preLoopStatements.Add(SyntaxFactory.LocalDeclarationStatement(CommonConversions.CreateVariableDeclarationAndAssignment(variableName, value)));
            }
            return ValidSyntaxFactory.IdentifierName(variableName);
        }
        if (toNeedsVariable) csToValue = ExtractVariable("loopTo", csToValue);
        if (stepNeedsVariable) csStepValue = ExtractVariable("loopStep", csStepValue);

        var (csCondition, csStep) = ConvertConditionAndStepClause(stmt, id, csToValue, csStepValue);
        // A length can't be negative, so subtracting one from it can't overflow
        if (!toNeedsVariable && IsLengthMinusOne(stmt.ToValue.SkipIntoParens())
            && csCondition is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LessThanOrEqualExpression, Right: BinaryExpressionSyntax csSubtraction }) {
            csCondition = SyntaxFactory.BinaryExpression(SyntaxKind.LessThanExpression, id, csSubtraction.Left);
        }

        var block = SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements));
        var forStatementSyntax = SyntaxFactory.ForStatement(
            declaration,
            SyntaxFactory.SeparatedList(initializers),
            csCondition,
            SyntaxFactory.SingletonSeparatedList(csStep),
            block.UnpackNonNestedBlock());
        return SyntaxFactory.List(preLoopStatements.Concat(new[] { forStatementSyntax }));
    }

    private async Task<(IReadOnlyCollection<CommonConversions.VariablesDeclaration> Variables, IReadOnlyCollection<CSharpSyntaxNode> Methods)> SplitVariableDeclarationsAsync(VBSyntax.VariableDeclaratorSyntax v, bool preferExplicitType = false)
    {
        return await CommonConversions.SplitVariableDeclarationsAsync(v, _declaredElsewhere, preferExplicitType);
    }

    /// <summary>
    /// A local or ByVal parameter that the loop doesn't write (directly, ByRef or in a lambda), and that no lambda captures, has the same value at every iteration.
    /// A ByRef parameter may be changed through what it refers to, e.g. a field the loop sets.
    /// An error handler outside the loop may change the local then resume inside the loop.
    /// </summary>
    private bool IsLocalUnchangedByLoop(VBSyntax.ExpressionSyntax vbValue, VBSyntax.ForBlockSyntax loop, ISymbol controlVarSymbol)
    {
        var symbol = GetUnaliasedLocalOrNull(vbValue);
        if (symbol == null || SymbolEqualityComparer.Default.Equals(symbol, controlVarSymbol)) return false;
        // An object could be changed without writing the local, then convert to a different number
        var type = symbol.GetSymbolType().GetNullableUnderlyingType() ?? symbol.GetSymbolType();
        if (!type.IsNumericType() && !type.IsEnumType() && type is not IArrayTypeSymbol and not { SpecialType: SpecialType.System_String }) return false;
        if (!loop.Statements.Any()) return true;
        if (loop.GetAncestor<VBSyntax.MethodBlockBaseSyntax>()?.DescendantNodes().Any(n => n.IsKind(VBasic.SyntaxKind.OnErrorGoToLabelStatement)) == true) return false;
        var dataFlow = _semanticModel.AnalyzeDataFlow(loop.Statements.First(), loop.Statements.Last());
        return dataFlow.Succeeded && !dataFlow.WrittenInside.Contains(symbol, SymbolEqualityComparer.Default)
            && !loop.DescendantNodes().OfType<VBSyntax.ObjectCreationExpressionSyntax>().Any(creation => MayWriteByRef(creation, symbol));
    }

    /// <summary>
    /// Data flow analysis doesn't count a constructor's ByRef arguments as written
    /// </summary>
    private bool MayWriteByRef(VBSyntax.ObjectCreationExpressionSyntax creation, ISymbol symbol) =>
        creation.ArgumentList?.Arguments.Any(a => a is VBSyntax.SimpleArgumentSyntax { Expression: VBSyntax.IdentifierNameSyntax name } && RefersTo(name, symbol)
            && _semanticModel.GetOperation(a) is not IArgumentOperation { Parameter.RefKind: RefKind.None }) == true;

    /// <summary>
    /// The end of the loop is a local the loop doesn't change, or the length of an array or string in one, optionally with a constant added or subtracted
    /// </summary>
    private bool IsToUnchangedByLoop(VBSyntax.ForBlockSyntax loop, ExpressionSyntax csToValue, ITypeSymbol controlVarType, ISymbol controlVarSymbol, bool declaresControlVariable)
    {
        // An Object control variable only gets a type C# can compare when To is extracted
        if (controlVarSymbol?.GetSymbolType()?.SpecialType == SpecialType.System_Object) return false;
        var value = loop.ForStatement.ToValue.SkipIntoParens();
        if (IsBareOrCheaplyConverted(value, csToValue, controlVarType)) return IsLocalUnchangedByLoop(value, loop, controlVarSymbol);
        // Any of the rest may throw, which mustn't happen after assigning a control variable that's visible outside the loop
        if (!declaresControlVariable || !SymbolEqualityComparer.Default.Equals(_semanticModel.GetTypeInfo(value).Type, controlVarType)) return false;
        if (value is VBSyntax.BinaryExpressionSyntax binary && binary.IsKind(VBasic.SyntaxKind.AddExpression, VBasic.SyntaxKind.SubtractExpression)
            && controlVarType.IsIntegralType() && _semanticModel.GetConstantValue(binary.Right).HasValue) {
            value = binary.Left.SkipIntoParens();
        }
        return IsLocalUnchangedByLoop(GetLengthOwnerOrNull(value) ?? value, loop, controlVarSymbol);
    }

    private bool IsLengthMinusOne(VBSyntax.ExpressionSyntax vbValue) =>
        vbValue is VBSyntax.BinaryExpressionSyntax { RawKind: (int)VBasic.SyntaxKind.SubtractExpression } subtraction
        && GetLengthOwnerOrNull(subtraction.Left.SkipIntoParens()) != null && _semanticModel.GetConstantValue(subtraction.Right).Value is 1;

    private VBSyntax.ExpressionSyntax GetLengthOwnerOrNull(VBSyntax.ExpressionSyntax vbValue) =>
        vbValue is VBSyntax.MemberAccessExpressionSyntax { Expression: { } owner }
        && _semanticModel.GetSymbolInfo(vbValue).Symbol is IPropertySymbol { Name: "Length", ContainingType.SpecialType: SpecialType.System_Array or SpecialType.System_String }
            ? owner : null;

    /// <summary>
    /// Converting to the step's C# type can't throw and is cheap for an enum to its underlying type or a widening numeric conversion, so then it's as good as the bare name
    /// </summary>
    private bool IsBareOrCheaplyConverted(VBSyntax.ExpressionSyntax vbStep, ExpressionSyntax csStep, ITypeSymbol csStepType)
    {
        var unparenthesized = csStep.SkipIntoParens();
        if (unparenthesized is IdentifierNameSyntax) return true;
        if (unparenthesized is not CastExpressionSyntax { Expression: var castOperand } || castOperand.SkipIntoParens() is not IdentifierNameSyntax) return false;
        var stepType = _semanticModel.GetTypeInfo(vbStep).Type;
        if (stepType == null || csStepType == null) return false;
        if (stepType is INamedTypeSymbol { EnumUnderlyingType: { } underlyingType }) return SymbolEqualityComparer.Default.Equals(underlyingType, csStepType);
        var conversion = _semanticModel.Compilation.ClassifyCommonConversion(stepType, csStepType);
        return stepType.IsNumericType() && conversion.IsImplicit && conversion.IsNumeric;
    }

    /// <summary>
    /// A Nullable converted to a value type throws for Nothing, as may anything with side effects
    /// </summary>
    private bool MayThrow(VBSyntax.ExpressionSyntax vbValue) =>
        !IsEvaluatedTheSameTwice(_semanticModel.GetOperation(vbValue))
        || _semanticModel.GetTypeInfo(vbValue) is { Type: var type, ConvertedType: var convertedType } && type.IsNullable() && !convertedType.IsNullable();

    private bool IsSeenAfterAnException(VBSyntax.ForBlockSyntax loop, ISymbol symbol)
    {
        var method = loop.Ancestors().FirstOrDefault(a => a is VBSyntax.MethodBlockBaseSyntax or VBSyntax.LambdaExpressionSyntax);
        var isHandled = loop.Ancestors().TakeWhile(a => a != method).Any(a => a is VBSyntax.TryBlockSyntax)
                        || method != null && method.DescendantNodes().Any(n => n is VBSyntax.OnErrorGoToStatementSyntax or VBSyntax.OnErrorResumeNextStatementSyntax);
        if (!isHandled) return false;
        // A function's return variable is read when it returns
        if (symbol is ILocalSymbol { IsFunctionValue: true }) return true;
        return _semanticModel.AnalyzeDataFlow(loop) is not { Succeeded: true } dataFlow || dataFlow.ReadOutside.Contains(symbol, SymbolEqualityComparer.Default);
    }

    /// <summary>
    /// From keeps its value while To and Step are evaluated if it's a local or ByVal parameter that they don't write (directly or ByRef) and no lambda captures
    /// </summary>
    private bool IsUnchangedBy(VBSyntax.ExpressionSyntax from, IEnumerable<VBSyntax.ExpressionSyntax> others)
    {
        var symbol = GetUnaliasedLocalOrNull(from);
        return symbol != null && others.All(e => _semanticModel.AnalyzeDataFlow(e) is { Succeeded: true } dataFlow && !dataFlow.WrittenInside.Contains(symbol, SymbolEqualityComparer.Default));
    }

    /// <summary>
    /// A local (not Static) or ByVal parameter that no lambda captures: only code that names it can change it
    /// </summary>
    private ISymbol GetUnaliasedLocalOrNull(VBSyntax.ExpressionSyntax vbValue)
    {
        var symbol = _semanticModel.GetOperation(vbValue) switch {
            ILocalReferenceOperation local when !local.Local.IsStatic => (ISymbol)local.Local,
            IParameterReferenceOperation { Parameter.RefKind: RefKind.None } parameter => parameter.Parameter,
            _ => null
        };
        return symbol == null || _semanticModel.IsCapturedByAnyLambdaInMethod(symbol, vbValue) ? null : symbol;
    }

    private bool RefersTo(VBSyntax.ExpressionSyntax vbExpression, ISymbol symbol) =>
        vbExpression.DescendantNodesAndSelf().OfType<VBSyntax.IdentifierNameSyntax>()
            .Any(name => string.Equals(name.Identifier.ValueText, symbol.Name, StringComparison.OrdinalIgnoreCase) && SymbolEqualityComparer.Default.Equals(_semanticModel.GetSymbolInfo(name).Symbol, symbol));

    /// <summary>
    /// The step is added to the control variable: for an enum, that's an integer of its underlying type
    /// </summary>
    private static ITypeSymbol GetCsStepType(ITypeSymbol controlVarType) =>
        controlVarType is INamedTypeSymbol nt && nt.IsEnumType() ? nt.EnumUnderlyingType : controlVarType;

    private async Task<ExpressionSyntax> ConvertStepValueAsync(VBSyntax.ForStatementSyntax stmt, ITypeSymbol controlVarType)
    {
        var vbStepValue = stmt.StepClause?.StepValue;
        var csStepType = GetCsStepType(controlVarType);
        var csStepValue = await vbStepValue.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        return CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(vbStepValue, csStepValue?.SkipIntoParens(), forceTargetType: csStepType);
    }

    private (ExpressionSyntax, ExpressionSyntax) ConvertConditionAndStepClause(VBSyntax.ForStatementSyntax stmt, ExpressionSyntax id, ExpressionSyntax csToValue, ExpressionSyntax csStepValue)
    {
        var vbStepValue = stmt.StepClause?.StepValue;

        var nonNegativeCondition = SyntaxFactory.BinaryExpression(SyntaxKind.LessThanOrEqualExpression, id, csToValue);
        var negativeCondition = SyntaxFactory.BinaryExpression(SyntaxKind.GreaterThanOrEqualExpression, id, csToValue);
        if (csStepValue == null) {
            return (nonNegativeCondition, SyntaxFactory.PostfixUnaryExpression(SyntaxKind.PostIncrementExpression, id));
        }

        ExpressionSyntax csCondition;
        ExpressionSyntax csStep = SyntaxFactory.AssignmentExpression(SyntaxKind.AddAssignmentExpression, id, csStepValue);
        var vbStepConstValue = _semanticModel.GetConstantValue(vbStepValue);
        var constValue = !vbStepConstValue.HasValue ? null : (dynamic)vbStepConstValue.Value;
        if (constValue == null) {
            var ifStepNonNegative = SyntaxFactory.BinaryExpression(SyntaxKind.GreaterThanOrEqualExpression, csStepValue, CommonConversions.Literal(0));
            csCondition = SyntaxFactory.ConditionalExpression(ifStepNonNegative, nonNegativeCondition, negativeCondition);
        } else if (constValue < 0) {
            csCondition = negativeCondition;
            if (csStepValue is PrefixUnaryExpressionSyntax pues && pues.OperatorToken.IsKind(SyntaxKind.MinusToken)) {
                csStep = SyntaxFactory.AssignmentExpression(SyntaxKind.SubtractAssignmentExpression, id, pues.Operand);
            }
        } else {
            csCondition = nonNegativeCondition;
        }

        return (csCondition, csStep);
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitForEachBlock(VBSyntax.ForEachBlockSyntax node)
    {
        var stmt = node.ForEachStatement;

        TypeSyntax type;
        SyntaxToken id;
        List<StatementSyntax> statements = new List<StatementSyntax>();
        if (stmt.ControlVariable is VBSyntax.VariableDeclaratorSyntax vds) {
            var declaration = (await SplitVariableDeclarationsAsync(vds)).Variables.Single().Decl;
            type = declaration.Type;
            id = declaration.Variables.Single().Identifier;
        } else if (_semanticModel.GetSymbolInfo(stmt.ControlVariable).Symbol is { } varSymbol) {
            var variableType = varSymbol.GetSymbolType();
            var explicitCastWouldHaveNoEffect = variableType?.SpecialType == SpecialType.System_Object || _semanticModel.GetTypeInfo(stmt.Expression).ConvertedType.IsEnumerableOfExactType(variableType);
            type = CommonConversions.GetTypeSyntax(varSymbol.GetSymbolType(), explicitCastWouldHaveNoEffect);
            var v = await stmt.ControlVariable.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
            if (_localsToInlineInLoop.Contains(varSymbol, SymbolEqualityComparer.IncludeNullability) && v is IdentifierNameSyntax vId) {
                id = vId.Identifier;
            } else {
                id = CommonConversions.CsEscapedIdentifier(GetUniqueVariableNameInScope(node, "current" + varSymbol.Name.ToPascalCase()));
                statements.Add(SyntaxFactory.ExpressionStatement(SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, v, ValidSyntaxFactory.IdentifierName(id))));
            }
        } else {
            var v = await stmt.ControlVariable.AcceptAsync<IdentifierNameSyntax>(_expressionVisitor);
            id = v.Identifier;
            type = ValidSyntaxFactory.VarType;
        }

        var block = SyntaxFactory.Block(statements.Concat(await ConvertStatementsAsync(node.Statements)));
        var csExpression = await stmt.Expression.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        return SingleStatement(SyntaxFactory.ForEachStatement(
            type,
            id,
            CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(stmt.Expression, csExpression),
            block.UnpackNonNestedBlock()
        ));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitLabelStatement(VBSyntax.LabelStatementSyntax node)
    {
        return SingleStatement(SyntaxFactory.LabeledStatement(CommonConversions.CsEscapedIdentifier(node.LabelToken.Text), SyntaxFactory.EmptyStatement()));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitGoToStatement(VBSyntax.GoToStatementSyntax node)
    {
        return SingleStatement(SyntaxFactory.GotoStatement(SyntaxKind.GotoStatement,
            ValidSyntaxFactory.IdentifierName((node.Label.LabelToken.Text))));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitSelectBlock(VBSyntax.SelectBlockSyntax node)
    {
        var vbExpr = node.SelectStatement.Expression;
        var vbEquality = CommonConversions.VisualBasicEqualityComparison;

        var csSwitchExpr = await vbExpr.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        csSwitchExpr = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(vbExpr, csSwitchExpr);
        var switchExprTypeInfo = _semanticModel.GetTypeInfo(vbExpr);
        var isObjectComparison = switchExprTypeInfo.ConvertedType.SpecialType == SpecialType.System_Object;
        var isStringComparison = !isObjectComparison && switchExprTypeInfo.ConvertedType?.SpecialType == SpecialType.System_String || switchExprTypeInfo.ConvertedType?.IsArrayOf(SpecialType.System_Char) == true;
        var caseInsensitiveStringComparison = vbEquality.OptionCompareTextCaseInsensitive &&
                                              isStringComparison;
        if (isStringComparison && !caseInsensitiveStringComparison) {
            csSwitchExpr = vbEquality.VbCoerceToNonNullString(vbExpr, csSwitchExpr, switchExprTypeInfo);
        }

        // Unlike VB, C# has no Date constants
        var canUseConstants = (switchExprTypeInfo.ConvertedType.GetNullableUnderlyingType() ?? switchExprTypeInfo.ConvertedType).SpecialType != SpecialType.System_DateTime;
        var nullableConverter = CommonConversions.TypeConversionAnalyzer.NullableExpressionsConverter;
        var usedConstantValues = new HashSet<object>();
        var sections = new List<SwitchSectionSyntax>();
        foreach (var block in node.CaseBlocks) {
            var labels = new List<SwitchLabelSyntax>();
            foreach (var c in block.CaseStatement.Cases) {
                var (value, kind) = c switch {
                    VBSyntax.SimpleCaseClauseSyntax simple => (simple.Value, VBasic.SyntaxKind.CaseEqualsClause),
                    VBSyntax.RelationalCaseClauseSyntax r when r.IsKind(VBasic.SyntaxKind.CaseEqualsClause, VBasic.SyntaxKind.CaseNotEqualsClause) => (r.Value, r.Kind()),
                    _ => default
                };
                if (value != null) {
                    var originalExpressionSyntax = await value.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
                    var caseTypeInfo = _semanticModel.GetTypeInfo(value);
                    // VB compares in the case's ConvertedType, e.g. Double? for an Integer and a Double?
                    var caseTargetType = AsEnumIfUnderlyingType(caseTypeInfo.ConvertedType, switchExprTypeInfo.ConvertedType);
                    var typeConversionKind = CommonConversions.TypeConversionAnalyzer.AnalyzeConversion(value, forceTargetType: caseTargetType);
                    var correctTypeExpressionSyntax = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(value, originalExpressionSyntax, typeConversionKind, true, true, forceTargetType: caseTargetType);
                    var constantValue = _semanticModel.GetConstantValue(value);
                    var canBeLabel = canUseConstants && kind == VBasic.SyntaxKind.CaseEqualsClause && correctTypeExpressionSyntax.IsConst && !nullableConverter.IsNothingConvertedToNullable(value) && (!constantValue.HasValue || usedConstantValues.Add(constantValue.Value));

                    // Pass both halves in case we can optimize away the check based on the switch expr
                    var wrapForStringComparison = isStringComparison && (caseInsensitiveStringComparison ||
                                                                         vbEquality.VbCoerceToNonNullString(vbExpr, csSwitchExpr, switchExprTypeInfo, true, value, originalExpressionSyntax, caseTypeInfo, false).rhs != originalExpressionSyntax);

                    // The object and string comparisons convert the case themselves
                    var csExpressionToUse = isObjectComparison || !correctTypeExpressionSyntax.IsConst && vbEquality.GetObjectEqualityType(switchExprTypeInfo, caseTypeInfo) != VisualBasicEqualityComparison.RequiredType.None
                        ? originalExpressionSyntax
                        : correctTypeExpressionSyntax.Expr;

                    var caseSwitchLabelSyntax = !isObjectComparison && !wrapForStringComparison && canBeLabel
                        ? (SwitchLabelSyntax)SyntaxFactory.CaseSwitchLabel(csExpressionToUse)
                        : WrapInCasePatternSwitchLabelSyntax(node, value, csExpressionToUse, kind);
                    labels.Add(caseSwitchLabelSyntax);
                } else if (c is VBSyntax.ElseCaseClauseSyntax) {
                    labels.Add(SyntaxFactory.DefaultSwitchLabel());
                } else if (c is VBSyntax.RelationalCaseClauseSyntax relational) {

                    var operatorKind = VBasic.VisualBasicExtensions.Kind(relational);
                    var csRelationalValue = await relational.Value.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
                    CasePatternSwitchLabelSyntax caseSwitchLabelSyntax;
                    if (isObjectComparison) {
                        caseSwitchLabelSyntax = WrapInCasePatternSwitchLabelSyntax(node, relational.Value, csRelationalValue, operatorKind);
                    }
                    else if (isStringComparison && ComparesAsStringOrObject(relational.Value)) {
                        var varName = CommonConversions.CsEscapedIdentifier(GetUniqueVariableNameInScope(node, "case"));
                        caseSwitchLabelSyntax = VarWhen(varName, CompareStringWithCase(ValidSyntaxFactory.IdentifierName(varName), switchExprTypeInfo, relational.Value, csRelationalValue, GetComparisonKind(operatorKind)));
                    }
                    else if (canUseConstants && !isStringComparison && _semanticModel.GetConstantValue(relational.Value).HasValue) {
                        csRelationalValue = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(relational.Value, csRelationalValue);
                        var operatorToken = SyntaxFactory.Token(GetRelationalPatternTokenKind(operatorKind));
                        caseSwitchLabelSyntax = SyntaxFactory.CasePatternSwitchLabel(
                            SyntaxFactory.RelationalPattern(operatorToken, csRelationalValue),
                            SyntaxFactory.Token(SyntaxKind.ColonToken));
                    }
                    else {
                        var varName = CommonConversions.CsEscapedIdentifier(GetUniqueVariableNameInScope(node, "case"));
                        ExpressionSyntax csLeft = ValidSyntaxFactory.IdentifierName(varName);
                        csRelationalValue = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(relational.Value, csRelationalValue);
                        var binaryExp = SyntaxFactory.BinaryExpression(operatorKind.ConvertToken(), csLeft, csRelationalValue);
                        caseSwitchLabelSyntax = VarWhen(varName, binaryExp);
                    }
                    labels.Add(caseSwitchLabelSyntax);
                } else if (c is VBSyntax.RangeCaseClauseSyntax range) {
                    var varName = CommonConversions.CsEscapedIdentifier(GetUniqueVariableNameInScope(node, "case"));
                    ExpressionSyntax csCaseVar = ValidSyntaxFactory.IdentifierName(varName);
                    var lowerBound = await range.LowerBound.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
                    ExpressionSyntax lowerBoundCheck;
                    if (isObjectComparison) {
                        var caseTypeInfo = _semanticModel.GetTypeInfo(range.LowerBound);
                        lowerBoundCheck = ComparisonAdjustedForStringComparison(node, range.LowerBound, caseTypeInfo, lowerBound, csCaseVar, switchExprTypeInfo, ComparisonKind.LessThanOrEqual);
                    } else if (isStringComparison && ComparesAsStringOrObject(range.LowerBound)) {
                        lowerBoundCheck = CompareStringWithCase(csCaseVar, switchExprTypeInfo, range.LowerBound, lowerBound, ComparisonKind.LessThanOrEqual, true);
                    } else {
                        lowerBound = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(range.LowerBound, lowerBound);
                        var (lowerBoundForComparison, csCaseVarForLower) = CastBothToUnderlyingTypeIfEnum(switchExprTypeInfo.ConvertedType, lowerBound, csCaseVar);
                        lowerBoundCheck = SyntaxFactory.BinaryExpression(SyntaxKind.LessThanOrEqualExpression, lowerBoundForComparison, csCaseVarForLower);
                    }
                    var upperBound = await range.UpperBound.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
                    ExpressionSyntax upperBoundCheck;
                    if (isObjectComparison) {
                        var caseTypeInfo = _semanticModel.GetTypeInfo(range.UpperBound);
                        upperBoundCheck = ComparisonAdjustedForStringComparison(node, range.UpperBound, switchExprTypeInfo, csCaseVar, upperBound, caseTypeInfo, ComparisonKind.LessThanOrEqual);
                    } else if (isStringComparison && ComparesAsStringOrObject(range.UpperBound)) {
                        upperBoundCheck = CompareStringWithCase(csCaseVar, switchExprTypeInfo, range.UpperBound, upperBound, ComparisonKind.LessThanOrEqual);
                    } else {
                        upperBound = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(range.UpperBound, upperBound);
                        var (csCaseVarForUpper, upperBoundForComparison) = CastBothToUnderlyingTypeIfEnum(switchExprTypeInfo.ConvertedType, csCaseVar, upperBound);
                        upperBoundCheck = SyntaxFactory.BinaryExpression(SyntaxKind.LessThanOrEqualExpression, csCaseVarForUpper, upperBoundForComparison);
                    }
                    var withinBounds = SyntaxFactory.BinaryExpression(SyntaxKind.LogicalAndExpression, lowerBoundCheck, upperBoundCheck);
                    labels.Add(VarWhen(varName, withinBounds));
                } else {
                    throw new NotSupportedException(c.Kind().ToString());
                }
            }

            var csBlockStatements = (await ConvertStatementsAsync(block.Statements)).ToList();
            if (!DefinitelyExits(csBlockStatements.LastOrDefault())) {
                csBlockStatements.Add(SyntaxFactory.BreakStatement());
            }
            var hasLocalDeclaration = csBlockStatements.Any(s => s.IsKind(SyntaxKind.LocalDeclarationStatement));
            var list = hasLocalDeclaration
                ? SingleStatement(SyntaxFactory.Block(csBlockStatements))
                : SyntaxFactory.List(csBlockStatements);
            sections.Add(SyntaxFactory.SwitchSection(SyntaxFactory.List(labels), list));
        }

        var switchStatementSyntax = ValidSyntaxFactory.SwitchStatement(csSwitchExpr, sections);
        return SingleStatement(switchStatementSyntax);
    }

    private static bool DefinitelyExits(StatementSyntax statement)
    {
        if (statement == null) {
            return false;
        }

        StatementSyntax GetLastStatement(StatementSyntax node) => node is BlockSyntax block ? block.Statements.LastOrDefault() : node;
        bool IsExitStatement(StatementSyntax node)
        {
            node = GetLastStatement(node);
            return node != null && node.IsKind(SyntaxKind.ReturnStatement, SyntaxKind.BreakStatement, SyntaxKind.ThrowStatement, SyntaxKind.ContinueStatement);
        }

        if (IsExitStatement(statement)) {
            return true;
        }

        if (statement is not IfStatementSyntax ifStatement) {
            return false;
        }

        while(ifStatement.Else != null) {
            if (!IsExitStatement(ifStatement.Statement)) {
                return false;
            }

            if (ifStatement.Else.Statement is IfStatementSyntax x) {
                ifStatement = x;
            } else {
                return IsExitStatement(ifStatement.Else.Statement);
            }
        }

        return false;
    }

    /// <summary>VB compares an enum as its underlying type, which C# doesn't allow</summary>
    private ITypeSymbol AsEnumIfUnderlyingType(ITypeSymbol type, ITypeSymbol switchType)
    {
        var enumType = switchType.GetNullableUnderlyingType() ?? switchType;
        if (enumType is not INamedTypeSymbol { EnumUnderlyingType: { } underlying } || !underlying.Equals(type.GetNullableUnderlyingType() ?? type, SymbolEqualityComparer.Default)) return type;
        return type.IsNullable() ? _semanticModel.Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(enumType) : enumType;
    }

    /// <summary>
    /// When the switch expression is an enum, C# does not support &lt;= comparisons directly on enum values.
    /// Cast both sides to the enum's underlying integer type so the comparison compiles.
    /// </summary>
    private (ExpressionSyntax Left, ExpressionSyntax Right) CastBothToUnderlyingTypeIfEnum(ITypeSymbol switchExprType, ExpressionSyntax left, ExpressionSyntax right)
    {
        var enumType = switchExprType?.IsEnumType() == true ? switchExprType as INamedTypeSymbol
            : switchExprType?.GetNullableUnderlyingType() as INamedTypeSymbol;
        if (enumType?.EnumUnderlyingType is not { } underlyingType) {
            return (left, right);
        }
        var typeSyntax = CommonConversions.GetTypeSyntax(underlyingType);
        return (ValidSyntaxFactory.CastExpression(typeSyntax, left), ValidSyntaxFactory.CastExpression(typeSyntax, right));
    }

    private static CasePatternSwitchLabelSyntax VarWhen(SyntaxToken varName, ExpressionSyntax binaryExp)
    {
        var patternMatch = ValidSyntaxFactory.VarPattern(varName);
        return SyntaxFactory.CasePatternSwitchLabel(patternMatch,
            SyntaxFactory.WhenClause(binaryExp), SyntaxFactory.Token(SyntaxKind.ColonToken));
    }

    private async Task<(ExpressionSyntax Reusable, SyntaxList<StatementSyntax> Statements, ExpressionSyntax SingleUse)> GetExpressionWithoutSideEffectsAsync(VBSyntax.ExpressionSyntax vbExpr, string variableNameBase)
    {
        var expr = await vbExpr.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        expr = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(vbExpr, expr);
        SyntaxList<StatementSyntax> stmts = SyntaxFactory.List<StatementSyntax>();
        ExpressionSyntax exprWithoutSideEffects;
        ExpressionSyntax reusableExprWithoutSideEffects;
        if (IsReusableReadOnlyLocalKind(_semanticModel.GetSymbolInfo(vbExpr).Symbol) || await CanEvaluateMultipleTimesAsync(vbExpr)) {
            exprWithoutSideEffects = expr;
            reusableExprWithoutSideEffects = expr.WithoutSourceMapping();
        } else {
            TypeSyntax forceType = null;
            // VB's With uses a structure variable in place, but only copies a reference, so it keeps the original object even if the variable is reassigned
            if (_semanticModel.GetTypeInfo(vbExpr).Type?.IsReferenceType != true && _semanticModel.GetOperation(vbExpr.SkipIntoParens()).IsAssignableExpression()) {
                forceType = SyntaxFactory.RefType(ValidSyntaxFactory.VarType);
                expr = SyntaxFactory.RefExpression(expr);
            }

            var (stmt, id) = CreateLocalVariableWithUniqueName(vbExpr, variableNameBase, expr, forceType);
            if (forceType != null) id = RefLocalReferences.Mark(id, CommonConversions.GetTypeSyntax(_semanticModel.GetTypeInfo(vbExpr).Type));
            stmts = stmts.Add(stmt);
            reusableExprWithoutSideEffects = exprWithoutSideEffects = id;
        }

        return (reusableExprWithoutSideEffects, stmts, exprWithoutSideEffects);
    }

    private static bool IsReusableReadOnlyLocalKind(ISymbol symbol) => symbol is ILocalSymbol ls && (VBasic.VisualBasicExtensions.IsForEach(ls) || ls.IsUsing);

    private (StatementSyntax Declaration, IdentifierNameSyntax Reference) CreateLocalVariableWithUniqueName(VBSyntax.ExpressionSyntax vbExpr, string variableNameBase, ExpressionSyntax expr, TypeSyntax forceType = null)
    {
        var contextNode = vbExpr.GetAncestor<VBSyntax.MethodBlockBaseSyntax>() ?? (VBasic.VisualBasicSyntaxNode) vbExpr.Parent;
        return CreateLocalVariableWithUniqueName(contextNode, variableNameBase, expr, forceType);
    }

    private (StatementSyntax Declaration, IdentifierNameSyntax Reference) CreateLocalVariableWithUniqueName(VisualBasicSyntaxNode contextNode, string variableNameBase, ExpressionSyntax expr, TypeSyntax forceType = null)
    {
        var varName = GetUniqueVariableNameInScope(contextNode, variableNameBase);
        var stmt = CommonConversions.CreateLocalVariableDeclarationAndAssignment(varName, expr, forceType);
        return (stmt, ValidSyntaxFactory.IdentifierName(varName));
    }

    private async Task<bool> CanEvaluateMultipleTimesAsync(VBSyntax.ExpressionSyntax vbExpr)
    {
        return _semanticModel.GetConstantValue(vbExpr).HasValue || vbExpr.IsKind(VBasic.SyntaxKind.MeExpression) || vbExpr.SkipIntoParens() is VBSyntax.NameSyntax ns && await IsNeverMutatedAsync(ns);
    }

    private async Task<bool> IsNeverMutatedAsync(VBSyntax.NameSyntax ns)
    {
        var allowedLocation = Location.Create(ns.SyntaxTree, TextSpan.FromBounds(ns.GetAncestor<VBSyntax.MethodBlockBaseSyntax>().SpanStart, ns.Span.End));
        var symbol = _semanticModel.GetSymbolInfo(ns).Symbol;
        //Perf optimization: Looking across the whole solution is expensive, so assume non-local symbols are written somewhere
        return symbol.MatchesKind(SymbolKind.Parameter, SymbolKind.Local) && await CommonConversions.Document.Project.Solution.IsNeverWrittenAsync(symbol, allowedLocation);
    }

    private CasePatternSwitchLabelSyntax WrapInCasePatternSwitchLabelSyntax(VBSyntax.SelectBlockSyntax node, VBSyntax.ExpressionSyntax vbCase, ExpressionSyntax expression, VBasic.SyntaxKind caseClauseKind = VBasic.SyntaxKind.CaseEqualsClause)
    {
        var typeInfo = _semanticModel.GetTypeInfo(node.SelectStatement.Expression);
        var caseTypeInfo = _semanticModel.GetTypeInfo(vbCase);

        DeclarationPatternSyntax patternMatch;
        if (caseClauseKind == VBasic.SyntaxKind.CaseEqualsClause && _semanticModel.GetConstantValue(node.SelectStatement.Expression).Value is true && caseTypeInfo.Type?.SpecialType == SpecialType.System_Boolean) {
            patternMatch = SyntaxFactory.DeclarationPattern(
                SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.ObjectKeyword)),
                SyntaxFactory.DiscardDesignation());
        } else {
            var varName = CommonConversions.CsEscapedIdentifier(GetUniqueVariableNameInScope(node, "case"));
            patternMatch = ValidSyntaxFactory.VarPattern(varName);
            ExpressionSyntax csLeft = ValidSyntaxFactory.IdentifierName(varName), csRight = expression;
            expression = ComparisonAdjustedForStringComparison(node, vbCase, typeInfo, csLeft, csRight, caseTypeInfo, GetComparisonKind(caseClauseKind));
        }

        var colonToken = SyntaxFactory.Token(SyntaxKind.ColonToken);
        return SyntaxFactory.CasePatternSwitchLabel(patternMatch, SyntaxFactory.WhenClause(expression), colonToken);
    }

    private ComparisonKind GetComparisonKind(VBasic.SyntaxKind caseClauseKind) => caseClauseKind switch {
        VBasic.SyntaxKind.CaseLessThanClause => ComparisonKind.LessThan,
        VBasic.SyntaxKind.CaseLessThanOrEqualClause => ComparisonKind.LessThanOrEqual,
        VBasic.SyntaxKind.CaseEqualsClause => ComparisonKind.Equals,
        VBasic.SyntaxKind.CaseNotEqualsClause => ComparisonKind.NotEquals,
        VBasic.SyntaxKind.CaseGreaterThanOrEqualClause => ComparisonKind.GreaterThanOrEqual,
        VBasic.SyntaxKind.CaseGreaterThanClause => ComparisonKind.GreaterThan,
        _ => throw new ArgumentOutOfRangeException(nameof(caseClauseKind), caseClauseKind, null)
    };

    private static CS.SyntaxKind GetRelationalPatternTokenKind(VBasic.SyntaxKind caseClauseKind) => caseClauseKind switch {
        VBasic.SyntaxKind.CaseLessThanClause => CS.SyntaxKind.LessThanToken,
        VBasic.SyntaxKind.CaseLessThanOrEqualClause => CS.SyntaxKind.LessThanEqualsToken,
        VBasic.SyntaxKind.CaseGreaterThanOrEqualClause => CS.SyntaxKind.GreaterThanEqualsToken,
        VBasic.SyntaxKind.CaseGreaterThanClause => CS.SyntaxKind.GreaterThanToken,
        _ => throw new ArgumentOutOfRangeException(nameof(caseClauseKind), caseClauseKind, null)
    };

    private ExpressionSyntax ComparisonAdjustedForStringComparison(VBSyntax.SelectBlockSyntax node, VBSyntax.ExpressionSyntax vbCase, TypeInfo lhsTypeInfo, ExpressionSyntax csLeft, ExpressionSyntax csRight, TypeInfo rhsTypeInfo, ComparisonKind comparisonKind)
    {
        var vbEquality = CommonConversions.VisualBasicEqualityComparison;
        switch (_visualBasicEqualityComparison.GetObjectEqualityType(lhsTypeInfo, rhsTypeInfo)) {
            case VisualBasicEqualityComparison.RequiredType.Object:
                return vbEquality.GetFullExpressionForVbObjectComparison(csLeft, csRight, comparisonKind);
            case VisualBasicEqualityComparison.RequiredType.StringOnly when lhsTypeInfo.Type?.SpecialType == SpecialType.System_Char:
                // VB converts the case to a Char, so compares it as one
                csRight = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(vbCase, csRight);
                break;
            case VisualBasicEqualityComparison.RequiredType.StringOnly:
                // We know lhs isn't null, because we coalesce it in the switch expression, except for a case insensitive comparison, which handles null itself
                (csLeft, csRight) = vbEquality
                    .AdjustForVbStringComparison(node.SelectStatement.Expression, csLeft, lhsTypeInfo, true, vbCase, csRight, rhsTypeInfo, false);
                break;
        }
        return CommonConversions.TypeConversionAnalyzer.NullableExpressionsConverter.MatchWhenNeitherIsNothing(node.SelectStatement.Expression, csLeft, vbCase, csRight, GetSyntaxKind(comparisonKind));
    }

    private bool ComparesAsStringOrObject(VBSyntax.ExpressionSyntax vbCase) =>
        _semanticModel.GetTypeInfo(vbCase).ConvertedType?.SpecialType is SpecialType.System_String or SpecialType.System_Object;

    private ExpressionSyntax CompareStringWithCase(ExpressionSyntax csSwitchValue, TypeInfo switchTypeInfo, VBSyntax.ExpressionSyntax vbCase, ExpressionSyntax csCase, ComparisonKind comparisonKind, bool caseIsLeft = false)
    {
        var vbEquality = CommonConversions.VisualBasicEqualityComparison;
        if (vbEquality.GetObjectEqualityType(switchTypeInfo, _semanticModel.GetTypeInfo(vbCase)) == VisualBasicEqualityComparison.RequiredType.Object) {
            return caseIsLeft
                ? vbEquality.GetFullExpressionForVbObjectComparison(csCase, csSwitchValue, comparisonKind)
                : vbEquality.GetFullExpressionForVbObjectComparison(csSwitchValue, csCase, comparisonKind);
        }

        csCase = CommonConversions.TypeConversionAnalyzer.AddExplicitConversion(vbCase, csCase);
        var comparison = vbEquality.CompareSwitchValueWithString(csSwitchValue, switchTypeInfo, csCase, caseIsLeft);
        return SyntaxFactory.BinaryExpression(GetSyntaxKind(comparisonKind), comparison, LiteralConversions.GetLiteralExpression(0));
    }

    private CS.SyntaxKind GetSyntaxKind(ComparisonKind comparisonKind) => comparisonKind switch {
        ComparisonKind.LessThan => CS.SyntaxKind.LessThanExpression,
        ComparisonKind.LessThanOrEqual => CS.SyntaxKind.LessThanOrEqualExpression,
        ComparisonKind.Equals => CS.SyntaxKind.EqualsExpression,
        ComparisonKind.NotEquals => CS.SyntaxKind.NotEqualsExpression,
        ComparisonKind.GreaterThanOrEqual => CS.SyntaxKind.GreaterThanOrEqualExpression,
        ComparisonKind.GreaterThan => CS.SyntaxKind.GreaterThanExpression,
        _ => throw new ArgumentOutOfRangeException(nameof(comparisonKind), comparisonKind, null)
    };

    public override async Task<SyntaxList<StatementSyntax>> VisitWithBlock(VBSyntax.WithBlockSyntax node)
    {
        var (lhsExpression, prefixDeclarations, _) = await GetExpressionWithoutSideEffectsAsync(node.WithStatement.Expression, "withBlock");

        _withBlockLhs.Push(lhsExpression);
        try {
            var statements = await ConvertStatementsAsync(node.Statements);

            var statementSyntaxs = SyntaxFactory.List(prefixDeclarations.Concat(statements));
            return prefixDeclarations.Any()
                ? SingleStatement(SyntaxFactory.Block(statementSyntaxs))
                : statementSyntaxs;
        } finally {
            _withBlockLhs.Pop();
        }
    }

    public string GetUniqueVariableNameInScope(VBasic.VisualBasicSyntaxNode node, string variableNameBase)
    {
        return NameGenerator.CS.GetUniqueVariableNameInScope(_semanticModel, _generatedNames, node, variableNameBase);
    }

    public string GetUniqueLabelNameInScope(VBasic.VisualBasicSyntaxNode node, string labelNameBase)
    {
        return NameGenerator.CS.GetUniqueLabelNameInScope(_semanticModel, _generatedNames, node, labelNameBase);
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitTryBlock(VBSyntax.TryBlockSyntax node)
    {
        var block = SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements));
        return SingleStatement(
            SyntaxFactory.TryStatement(
                block,
                SyntaxFactory.List(await node.CatchBlocks.SelectAsync(async c => await ConvertCatchBlockAsync(c))),
                await ConvertFinallyBlockAsync(node.FinallyBlock)
            )
        );

        async Task<CatchClauseSyntax> ConvertCatchBlockAsync(VBasic.Syntax.CatchBlockSyntax node)
        {
            var stmt = node.CatchStatement;
            CatchDeclarationSyntax catcher = null;
            if (stmt.AsClause != null) {
                catcher = SyntaxFactory.CatchDeclaration(
                    ConvertTypeSyntax(stmt.AsClause.Type),
                    CommonConversions.ConvertIdentifier(stmt.IdentifierName.Identifier)
                );
            }

            var filter = await ConvertCatchFilterClauseAsync(stmt.WhenClause);
            var stmts = await node.Statements.SelectManyAsync(async s => (IEnumerable<StatementSyntax>)await s.Accept(CommentConvertingVisitor));
            return SyntaxFactory.CatchClause(
                catcher,
                filter,
                SyntaxFactory.Block(stmts)
            );
        }

        async Task<CatchFilterClauseSyntax> ConvertCatchFilterClauseAsync(VBasic.Syntax.CatchFilterClauseSyntax node)
        {
            if (node == null) return null;
            return SyntaxFactory.CatchFilterClause(await ConvertConditionAsync(node.Filter));
        }

        async Task<FinallyClauseSyntax> ConvertFinallyBlockAsync(VBasic.Syntax.FinallyBlockSyntax node)
        {
            if (node == null) return null;
            var stmts = await node.Statements.SelectManyAsync(async s => (IEnumerable<StatementSyntax>)await s.Accept(CommentConvertingVisitor));
            return SyntaxFactory.FinallyClause(SyntaxFactory.Block(stmts));
        }
    }

    private TypeSyntax ConvertTypeSyntax(VBSyntax.TypeSyntax vbType)
    {
        if (_semanticModel.GetSymbolInfo(vbType).Symbol is ITypeSymbol typeSymbol)
            return CommonConversions.GetTypeSyntax(typeSymbol);
        return SyntaxFactory.ParseTypeName(vbType.ToString());
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitSyncLockBlock(VBSyntax.SyncLockBlockSyntax node)
    {
        return SingleStatement(SyntaxFactory.LockStatement(
            await node.SyncLockStatement.Expression.AcceptAsync<ExpressionSyntax>(_expressionVisitor),
            SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements)).UnpackNonNestedBlock()
        ));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitUsingBlock(VBSyntax.UsingBlockSyntax node)
    {
        var statementSyntax = SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements));
        if (node.UsingStatement.Expression == null) {
            StatementSyntax stmt = statementSyntax;
            foreach (var v in node.UsingStatement.Variables.Reverse())
            foreach (var declaration in (await SplitVariableDeclarationsAsync(v)).Variables.Reverse())
                stmt = SyntaxFactory.UsingStatement(declaration.Decl, null, stmt);
            return SingleStatement(stmt);
        }

        var expr = await node.UsingStatement.Expression.AcceptAsync<ExpressionSyntax>(_expressionVisitor);
        var unpackPossiblyNestedBlock = statementSyntax.UnpackPossiblyNestedBlock(); // Allow reduced indentation for multiple usings in a row
        return SingleStatement(SyntaxFactory.UsingStatement(null, expr, unpackPossiblyNestedBlock));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitWhileBlock(VBSyntax.WhileBlockSyntax node)
    {
        return SingleStatement(SyntaxFactory.WhileStatement(
            await ConvertConditionAsync(node.WhileStatement.Condition),
            SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements)).UnpackNonNestedBlock()
        ));
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitDoLoopBlock(VBSyntax.DoLoopBlockSyntax node)
    {
        var statements = SyntaxFactory.Block(await ConvertStatementsAsync(node.Statements)).UnpackNonNestedBlock();

        if (node.DoStatement.WhileOrUntilClause is { } topClause) {
            return SingleStatement(SyntaxFactory.WhileStatement(await ConvertLoopContinueConditionAsync(topClause), statements));
        }

        var bottomCondition = node.LoopStatement.WhileOrUntilClause is { } bottomClause
            ? await ConvertLoopContinueConditionAsync(bottomClause)
            : SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression);
        return SingleStatement(SyntaxFactory.DoStatement(statements, bottomCondition));
    }

    /// <summary>
    /// C# only has While loops, so an Until loop continues while its condition is false.
    /// VB converts the Until condition to Boolean (Nothing to False) before negating it, so an Until loop continues while it's Nothing.
    /// </summary>
    private async Task<ExpressionSyntax> ConvertLoopContinueConditionAsync(VBSyntax.WhileOrUntilClauseSyntax clause)
    {
        var condition = await ConvertConditionAsync(clause.Condition);
        return clause.WhileOrUntilKeyword.IsKind(VBasic.SyntaxKind.UntilKeyword) ? condition.InvertCondition() : condition;
    }

    public override async Task<SyntaxList<StatementSyntax>> VisitCallStatement(VBSyntax.CallStatementSyntax node)
    {
        return SingleStatement(await node.Invocation.AcceptAsync<CSharpSyntaxNode>(_expressionVisitor));
    }

    private static SyntaxList<StatementSyntax> SingleStatement(StatementSyntax statement)
    {
        return SyntaxFactory.SingletonList(statement);
    }

    private static SyntaxList<StatementSyntax> SingleStatement(CSharpSyntaxNode node)
    {
        return SingleStatement(node is StatementSyntax statement
            ? statement
            : SyntaxFactory.ExpressionStatement((ExpressionSyntax)node));
    }
}