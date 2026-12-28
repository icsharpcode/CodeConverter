using ICSharpCode.CodeConverter.Util.FromRoslyn;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp;

namespace ICSharpCode.CodeConverter.CSharp;

internal class PerScopeState
{
    public record ScopeState(List<IHoistedNode> HoistedNodes, VBasic.SyntaxKind ExitableKind, bool IsBreakableInCs = false, bool IsTypeMember = false)
    {
        public void Add<T>(T additionalLocal) where T : IHoistedNode => HoistedNodes.Add(additionalLocal);
        public IEnumerable<T> OfType<T>() => HoistedNodes.OfType<T>();
    }

    public static SyntaxAnnotation AdditionalLocalAnnotation = new("CodeConverter.AdditionalLocal");
    private static readonly SyntaxAnnotation StaticLocalFieldAnnotation = new("CodeConverter.StaticLocalField");

    /// <summary>Locals that can't keep their VB name where they're declared in C#</summary>
    public Dictionary<ISymbol, string> RenamedLocals { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>A Static local becomes a field, whose name is chosen later</summary>
    public bool IsRenamed(ISymbol symbol) => symbol is ILocalSymbol { IsStatic: true } || RenamedLocals.ContainsKey(symbol);

    private readonly Stack<ScopeState> _hoistedNodesPerScope;

    public PerScopeState() =>_hoistedNodesPerScope = new Stack<ScopeState>();

    public void PushScope(VBasic.SyntaxKind exitableKind = default, bool isBreakableInCs = false, bool isTypeMember = false)
    {
        _hoistedNodesPerScope.Push(new ScopeState(new List<IHoistedNode>(), exitableKind, isBreakableInCs, isTypeMember));
    }

    public void PopScope() => _hoistedNodesPerScope.Pop();

    public void PopExpressionScope()
    {
        var statements = GetParameterlessFunctions();
        PopScope();
        foreach (var statement in statements) {
            Hoist(statement);
        }
    }

    public T Hoist<T>(T additionalLocal) where T : IHoistedNode
    {
        _hoistedNodesPerScope.Peek().Add(additionalLocal);
        return additionalLocal;
    }

    public int HoistedNodeCount => _hoistedNodesPerScope.Peek().HoistedNodes.Count;

    /// <summary>
    /// Hoists before the ones hoisted since <paramref name="index"/> was the <see cref="HoistedNodeCount"/>, so their declarations come first
    /// </summary>
    public T HoistAt<T>(int index, T additionalLocal) where T : IHoistedNode
    {
        _hoistedNodesPerScope.Peek().HoistedNodes.Insert(index, additionalLocal);
        return additionalLocal;
    }

    public T HoistToParent<T>(T additionalLocal) where T : IHoistedNode
    {
        _hoistedNodesPerScope.ElementAt(1).Add(additionalLocal);
        return additionalLocal;
    }

    public T HoistToType<T>(T additionalField) where T : IHoistedNode
    {
        _hoistedNodesPerScope.First(s => s.IsTypeMember).Add(additionalField);
        return additionalField;
    }

    public bool HasHoistedNodes => _hoistedNodesPerScope.Peek().HoistedNodes.Any();

    /// <summary>
    /// For an expression that has no statement of its own to hoist into, e.g. a field initializer.
    /// Declares the temporaries hoisted for it and writes back ByRef arguments before returning, as a statement would.
    /// Leaves the current scope as it was, since each variable sharing an initializer evaluates it separately.
    /// </summary>
    public Task<BlockSyntax> CreateReturnBlockAsync(VBasic.VisualBasicSyntaxNode vbNode, ExpressionSyntax expression, TypeSyntax resultType, SemanticModel semanticModel) =>
        CreateBlockAsync(vbNode, () => WithWriteBacksBefore(expression, "ret", () => resultType, SyntaxFactory.ReturnStatement), semanticModel);

    /// <inheritdoc cref="CreateReturnBlockAsync"/>
    public async Task<BlockSyntax> CreateBlockAsync(VBasic.VisualBasicSyntaxNode vbNode, Func<IReadOnlyCollection<StatementSyntax>> createStatements, SemanticModel semanticModel)
    {
        var currentScope = _hoistedNodesPerScope.Peek();
        _hoistedNodesPerScope.Push(currentScope with { HoistedNodes = currentScope.HoistedNodes.ToList() });
        try {
            var generatedNames = new HashSet<string>();
            var withLocals = await CreateLocalsAsync(vbNode, createStatements(), generatedNames, semanticModel);
            return SyntaxFactory.Block(CreateStatements(vbNode, withLocals, generatedNames, semanticModel));
        } finally {
            PopScope();
        }
    }

    public IReadOnlyCollection<AdditionalDeclaration> GetDeclarations()
    {
        return _hoistedNodesPerScope.Peek().OfType<AdditionalDeclaration>().ToArray();
    }

    /// <summary>
    /// VB copies a ByRef argument back to its property straight after the call, so before a statement that uses the result jumps away.
    /// When there are write-backs, evaluate the expression into a local, write back, then use that local. Without any, the single statement is kept.
    /// </summary>
    public IReadOnlyCollection<StatementSyntax> WithWriteBacksBefore(ExpressionSyntax expression, string resultPrefix, Func<TypeSyntax> getResultType,
        Func<ExpressionSyntax, StatementSyntax> createStatementUsingResult)
    {
        var writeBacks = TakeWriteBacks();
        if (!writeBacks.Any()) return new[] { createStatementUsingResult(expression) };

        var result = Hoist(new AdditionalDeclaration(resultPrefix, expression, getResultType()));
        return writeBacks.Append(createStatementUsingResult(result.IdentifierName)).ToArray();
    }

    private IReadOnlyCollection<StatementSyntax> TakeWriteBacks()
    {
        var hoistedNodes = _hoistedNodesPerScope.Peek().HoistedNodes;
        var writeBacks = hoistedNodes.OfType<AdditionalAssignment>().ToArray();
        hoistedNodes.RemoveAll(n => n is AdditionalAssignment);
        return writeBacks.Select(AdditionalAssignment.CreateAssignment).ToArray();
    }

    private StatementSyntax[] GetPostStatements()
    {
        var scopeState = _hoistedNodesPerScope.Peek();
        return scopeState.OfType<AdditionalAssignment>().Select(AdditionalAssignment.CreateAssignment)
            .Concat(scopeState.OfType<PostIfTrueBlock>().Select(arg => arg.CreateIfTrueBreakStatement()))
            .ToArray();
    }

    public IReadOnlyCollection<HoistedFunction> GetParameterlessFunctions()
    {
        return _hoistedNodesPerScope.Peek().OfType<HoistedFunction>().ToArray();
    }

    public IReadOnlyCollection<HoistedFieldFromVbStaticVariable> GetFields()
    {
        return _hoistedNodesPerScope.Peek().OfType<HoistedFieldFromVbStaticVariable>().ToArray();
    }

    public SyntaxList<StatementSyntax> CreateStatements(VBasic.VisualBasicSyntaxNode vbNode, IEnumerable<StatementSyntax> statements, HashSet<string> generatedNames, SemanticModel semanticModel)
    {
        var localFunctions = GetParameterlessFunctions(); 
        var newNames = localFunctions.ToDictionary(f => f.Id, f =>
            NameGenerator.CS.GetUniqueVariableNameInScope(semanticModel, generatedNames, vbNode, f.Prefix)
        );
        var functions = localFunctions.Select(f => f.AsLocalFunction(newNames[f.Id]));
        statements = ReplaceNames(functions.Concat(statements), newNames);
        return SyntaxFactory.List(statements);
    }

    public async Task<SyntaxList<StatementSyntax>> CreateLocalsAsync(VBasic.VisualBasicSyntaxNode vbNode, IEnumerable<StatementSyntax> csNodes, HashSet<string> generatedNames, SemanticModel semanticModel)
    {
        var preDeclarations = new List<StatementSyntax>();
        var postAssignments = new List<StatementSyntax>();
        var newNames = new Dictionary<string, string>();

        var additionalDeclarationInfo = GetDeclarations();
        foreach (var additionalLocal in additionalDeclarationInfo) {
            newNames.Add(additionalLocal.Id, NameGenerator.CS.GetUniqueVariableNameInScope(semanticModel, generatedNames, vbNode, additionalLocal.Prefix)); 
            var decl = CommonConversions.CreateVariableDeclarationAndAssignment(newNames[additionalLocal.Id],
                additionalLocal.Initializer, additionalLocal.Type);
            preDeclarations.Add(CS.SyntaxFactory.LocalDeclarationStatement(decl));
        }

        foreach (var additionalAssignment in GetPostStatements()) {
            postAssignments.Add(additionalAssignment);
        }

        var statementsWithUpdatedIds = ReplaceNames(preDeclarations.Concat(csNodes).Concat(postAssignments), newNames);

        return CS.SyntaxFactory.List(statementsWithUpdatedIds);
    }


    public async Task<SyntaxList<MemberDeclarationSyntax>> CreateVbStaticFieldsAsync(VBasic.VisualBasicSyntaxNode typeNode, INamedTypeSymbol namedTypeSymbol,
        IEnumerable<MemberDeclarationSyntax> csNodes, HashSet<string> generatedNames, SemanticModel semanticModel)
    {
        var declarations = new List<FieldDeclarationSyntax>();

        var fieldInfo = GetFields();
        var newNames = fieldInfo.ToDictionary(f => f.PrefixedOriginalVariableName, f =>
            NameGenerator.CS.GetUniqueVariableNameInScope(semanticModel, generatedNames, typeNode, f.FieldName)
        );
        foreach (var field in fieldInfo) {
            var decl = (field.Initializer != null) 
                ? CommonConversions.CreateVariableDeclarationAndAssignment(newNames[field.PrefixedOriginalVariableName], field.Initializer, field.Type)
                : SyntaxFactory.VariableDeclaration(field.Type, SyntaxFactory.SingletonSeparatedList(SyntaxFactory.VariableDeclarator(newNames[field.PrefixedOriginalVariableName])));
            var modifiers = new List<SyntaxToken> { CS.SyntaxFactory.Token(SyntaxKind.PrivateKeyword) };
            if (field.IsStatic || namedTypeSymbol.IsModuleType()) {
                modifiers.Add(CS.SyntaxFactory.Token(SyntaxKind.StaticKeyword));
            }
            declarations.Add(CS.SyntaxFactory.FieldDeclaration(CS.SyntaxFactory.List<AttributeListSyntax>(), CS.SyntaxFactory.TokenList(modifiers), decl).WithAdditionalAnnotations(StaticLocalFieldAnnotation));
        }

        var statementsWithUpdatedIds = ReplaceNames(declarations.Concat(csNodes), newNames);

        return CS.SyntaxFactory.List(statementsWithUpdatedIds);
    }

    /// <summary>
    /// C# runs static initializers in order, so the fields for Static locals go before the first one that could call the method using them
    /// </summary>
    public static IEnumerable<MemberDeclarationSyntax> WithStaticLocalFieldsBeforeUse(IReadOnlyCollection<MemberDeclarationSyntax> members)
    {
        var before = members.TakeWhile(m => !HasStaticInitializer(m)).ToArray();
        var after = members.Skip(before.Length).ToLookup(m => m.HasAnnotation(StaticLocalFieldAnnotation) && m.Modifiers.Any(SyntaxKind.StaticKeyword));
        return before.Concat(after[true]).Concat(after[false]);

        static bool HasStaticInitializer(MemberDeclarationSyntax member) => !member.HasAnnotation(StaticLocalFieldAnnotation) && member.Modifiers.Any(SyntaxKind.StaticKeyword) && member switch {
            FieldDeclarationSyntax f => f.Declaration.Variables.Any(v => v.Initializer is { Value: not LiteralExpressionSyntax }),
            PropertyDeclarationSyntax p => p.Initializer is { Value: not LiteralExpressionSyntax },
            _ => false
        };
    }

    public static IEnumerable<T> ReplaceNames<T>(IEnumerable<T> csNodes, Dictionary<string, string> newNames) where T : SyntaxNode
    {
        csNodes = csNodes.Select(csNode => ReplaceNames(csNode, newNames)).ToList();
        return csNodes;
    }

    public static T ReplaceNames<T>(T csNode, Dictionary<string, string> newNames) where T : SyntaxNode
    {
        return csNode.ReplaceNodes(csNode.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>(), (_, idns) => {
            if (TryGetValue(newNames, idns, out var newName)) {
                return idns.WithoutAnnotations(AdditionalLocalAnnotation).WithIdentifier(CommonConversions.CsEscapedIdentifier(newName));
            }
            return idns;
        });

        static bool TryGetValue(Dictionary<string, string> newNames, IdentifierNameSyntax idns, out string newName)
        {
            var ann = idns.GetAnnotations(AnnotationConstants.ParentPropertyAccessorKindAnnotation).FirstOrDefault();
            var key = GetPrefixedName(ann?.Data, idns.Identifier.ValueText);
            return newNames.TryGetValue(key, out newName);
        }
    }

    internal static string GetPrefixedName(string prefix, string name)
    {
        return string.IsNullOrEmpty(prefix) ? name : $"<{prefix}>.{name}";
    }

    public IEnumerable<StatementSyntax> ConvertExit(VBasic.SyntaxKind vbBlockKeywordKind)
    {
        var scopesToExit = _hoistedNodesPerScope.Where(x => x.ExitableKind != VBasic.SyntaxKind.None).TakeWhile(x => x.ExitableKind != vbBlockKeywordKind && x.IsBreakableInCs).ToArray();
        var assignmentExpression = CommonConversions.Literal(true);
        foreach (var scope in scopesToExit) {
            string prefix = "exit";
            var exitScopeVar = HoistConditionalBreakOrContinue(scope, prefix, vbBlockKeywordKind, SyntaxFactory.BreakStatement());
            assignmentExpression = SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, exitScopeVar.IdentifierName, assignmentExpression);
        }
        if (scopesToExit.Any()) yield return SyntaxFactory.ExpressionStatement(assignmentExpression);
        yield return SyntaxFactory.BreakStatement();
    }

    public IEnumerable<StatementSyntax> ConvertContinue(VBasic.SyntaxKind vbBlockKeywordKind)
    {
        var scopesToExit = _hoistedNodesPerScope.Where(x => x.ExitableKind is not VBasic.SyntaxKind.None).TakeWhile(x => x.ExitableKind != vbBlockKeywordKind && x.IsBreakableInCs).ToArray();
        // Select is breakable, but not continuable, so only need to break out of it on the way to something else, not if it's last.
        scopesToExit = Enumerable.Reverse(scopesToExit).SkipWhile(x => x.ExitableKind is VBasic.SyntaxKind.SelectKeyword).Reverse().ToArray();
        var assignmentExpression = CommonConversions.Literal(true);
        int i = 0;
        foreach (var scope in scopesToExit) {
            bool isContinue = i++ == scopesToExit.Length - 1;
            string prefix = isContinue ? "continue" : "break";
            StatementSyntax stmt = isContinue ? SyntaxFactory.ContinueStatement() : SyntaxFactory.BreakStatement();
            var scopeVar = HoistConditionalBreakOrContinue(scope, prefix, vbBlockKeywordKind, stmt);
            assignmentExpression = SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, scopeVar.IdentifierName, assignmentExpression);
        }

        if (scopesToExit.Any()) {
            yield return SyntaxFactory.ExpressionStatement(assignmentExpression);
            yield return SyntaxFactory.BreakStatement();
        } else {
            yield return SyntaxFactory.ContinueStatement();
        }
    }

    private static AdditionalDeclaration HoistConditionalBreakOrContinue(ScopeState scope, string prefix, Microsoft.CodeAnalysis.VisualBasic.SyntaxKind vbBlockKeywordKind, StatementSyntax stmt)
    {
        prefix += VBasic.SyntaxFactory.Token(vbBlockKeywordKind);
        var scopeVar = scope.HoistedNodes.OfType<AdditionalDeclaration>().FirstOrDefault(n => n.Prefix == prefix);
        if (scopeVar is null) {
            scopeVar = new AdditionalDeclaration(prefix, CommonConversions.Literal(false), SyntaxFactory.ParseTypeName("bool"));
            var ifTrue = new PostIfTrueBlock(scopeVar.IdentifierName, stmt);
            scope.HoistedNodes.Add(scopeVar);
            scope.HoistedNodes.Add(ifTrue);
        }

        return scopeVar;
    }
}