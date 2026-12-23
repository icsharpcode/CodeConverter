using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;
using SyntaxFactory = Microsoft.CodeAnalysis.VisualBasic.SyntaxFactory;
using SyntaxKind = Microsoft.CodeAnalysis.VisualBasic.SyntaxKind;

namespace ICSharpCode.CodeConverter.VB;

/// <summary>
/// A C# override may declare one accessor of a property and inherit the other. A VB Overrides property has to declare the
/// accessors of the property it overrides, as VB sees that property (BC30124, BC30362):
/// https://learn.microsoft.com/en-us/dotnet/visual-basic/language-reference/error-messages/property-without-a-readonly-or-writeonly-specifier-must-provide-both-a-get-and-a-set
/// So such an override becomes ReadOnly/WriteOnly where the overridden property has only that accessor, and otherwise gets the
/// missing accessor, calling the overridden one through MyBase at its access level, which is what C# inherits.
/// VB can't call an inherited accessor that is MustOverride, init-only from metadata, Private (even to a nested derived class, BC31108)
/// or Friend in another assembly, nor override it in any form; the property is then left as it is. A C# init accessor converts to a plain Set.
/// </summary>
internal static class OverriddenPropertyAccessors
{
    public static SyntaxKind? GetAccessLimitationOrNull(IPropertySymbol property, Compilation compilation)
    {
        if (GetMissingAccessorOrNull(property) is not { } isSetterMissing) return null;
        if (GetOverriddenAccessor(property.OverriddenProperty, isSetterMissing, compilation).Exists) return null;
        return isSetterMissing ? SyntaxKind.ReadOnlyKeyword : SyntaxKind.WriteOnlyKeyword;
    }

    public static AccessorBlockSyntax CreateMissingAccessorOrNull(IPropertySymbol property, Compilation compilation, SyntaxToken id,
        ParameterListSyntax parameterListOrNull, Func<TypeSyntax> getType)
    {
        if (GetMissingAccessorOrNull(property) is not { } isSetterMissing) return null;
        var overriddenAccessor = GetOverriddenAccessor(property.OverriddenProperty, isSetterMissing, compilation).CallableOrNull;
        if (overriddenAccessor is null or { DeclaredAccessibility: Accessibility.Private } || !compilation.IsSymbolAccessibleWithin(overriddenAccessor, property.ContainingType)) return null;

        var accessorModifiers = GetAccessorModifiers(property, overriddenAccessor);
        var baseProperty = CreateBasePropertyAccess(id, parameterListOrNull);
        return isSetterMissing ? CreateSetter(accessorModifiers, baseProperty, getType()) : CreateGetter(accessorModifiers, baseProperty);
    }

    /// <returns>Whether the setter (or else the getter) is the accessor an override of one accessor leaves to the overridden property</returns>
    private static bool? GetMissingAccessorOrNull(IPropertySymbol property)
    {
        if (property is not { IsOverride: true, OverriddenProperty: not null }) return null;
        if ((property.GetMethod == null) == (property.SetMethod == null)) return null;
        return property.SetMethod == null;
    }

    /// <remarks>
    /// An overridden property of the project being converted is an override completed the same way, so the accessor it inherits counts too,
    /// but VB can't call it through MyBase where a property on the way is MustOverride.
    /// A property of another assembly has only the accessors it declares, as VB reads it (e.g. HttpWebResponse.ContentType is ReadOnly to VB).
    /// That includes a referenced C# project, like <see cref="VbMemberNames"/> does: converted along with this one, it gets the missing accessor
    /// too, and an override of it here keeps BC30362.
    /// </remarks>
    private static (bool Exists, IMethodSymbol CallableOrNull) GetOverriddenAccessor(IPropertySymbol overridden, bool isSetter, Compilation compilation)
    {
        var isCallable = true;
        for (var current = overridden; current != null; current = current.IsOverride && VbMemberNames.IsConverted(current, compilation) ? current.OverriddenProperty : null) {
            var accessor = isSetter ? current.SetMethod : current.GetMethod;
            isCallable &= !current.IsAbstract;
            if (accessor != null) {
                var isUncallable = !isCallable || accessor.IsAbstract || accessor.IsInitOnly && !VbMemberNames.IsConverted(current, compilation);
                return (true, isUncallable ? null : accessor);
            }
        }
        return (false, null);
    }

    /// <remarks>
    /// An accessor is only allowed a modifier narrower than its property's. The override of a Protected Friend member of another assembly is Protected.
    /// </remarks>
    private static SyntaxTokenList GetAccessorModifiers(IPropertySymbol property, IMethodSymbol overriddenAccessor)
    {
        var accessibility = overriddenAccessor.DeclaredAccessibility;
        if (accessibility == Accessibility.ProtectedOrInternal && !SymbolEqualityComparer.Default.Equals(overriddenAccessor.ContainingAssembly, property.ContainingAssembly)) {
            accessibility = Accessibility.Protected;
        }
        if (accessibility >= property.DeclaredAccessibility) return default;
        return SyntaxFactory.TokenList(GetModifierKinds(accessibility).Select(kind => SyntaxFactory.Token(kind)));
    }

    private static IEnumerable<SyntaxKind> GetModifierKinds(Accessibility accessibility)
    {
        return accessibility switch {
            Accessibility.Private => new[] { SyntaxKind.PrivateKeyword },
            Accessibility.ProtectedAndInternal => new[] { SyntaxKind.PrivateKeyword, SyntaxKind.ProtectedKeyword },
            Accessibility.Protected => new[] { SyntaxKind.ProtectedKeyword },
            Accessibility.Internal => new[] { SyntaxKind.FriendKeyword },
            Accessibility.ProtectedOrInternal => new[] { SyntaxKind.ProtectedKeyword, SyntaxKind.FriendKeyword },
            _ => Array.Empty<SyntaxKind>()
        };
    }

    /// <remarks>
    /// The added accessor has no line of its own in the source, so it carries no source mapping: comments of the property's line stay on it.
    /// </remarks>
    private static ExpressionSyntax CreateBasePropertyAccess(SyntaxToken id, ParameterListSyntax parameterListOrNull)
    {
        var memberAccess = SyntaxFactory.SimpleMemberAccessExpression(SyntaxFactory.MyBaseExpression(), SyntaxFactory.IdentifierName(id.WithoutTrivia().WithoutSourceMapping()));
        if (parameterListOrNull == null || parameterListOrNull.Parameters.Count == 0) return memberAccess;
        var arguments = parameterListOrNull.Parameters.Select(p => (ArgumentSyntax)SyntaxFactory.SimpleArgument(
            SyntaxFactory.IdentifierName(p.Identifier.Identifier.WithoutTrivia().WithoutSourceMapping())));
        return SyntaxFactory.InvocationExpression(memberAccess, SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(arguments)));
    }

    private static AccessorBlockSyntax CreateGetter(SyntaxTokenList modifiers, ExpressionSyntax baseProperty)
    {
        var statement = SyntaxFactory.AccessorStatement(SyntaxKind.GetAccessorStatement, SyntaxFactory.Token(SyntaxKind.GetKeyword)).WithModifiers(modifiers);
        return SyntaxFactory.GetAccessorBlock(statement, SyntaxFactory.SingletonList<StatementSyntax>(SyntaxFactory.ReturnStatement(baseProperty)), SyntaxFactory.EndGetStatement());
    }

    /// <remarks>
    /// VB doesn't allow a property parameter named Value (BC32201), so the setter's parameter can't clash with one.
    /// </remarks>
    private static AccessorBlockSyntax CreateSetter(SyntaxTokenList modifiers, ExpressionSyntax baseProperty, TypeSyntax type)
    {
        var valueId = CommonConversions.IdentifierEscapedIfKeyword("value");
        var parameter = SyntaxFactory.Parameter(SyntaxFactory.ModifiedIdentifier(valueId)).WithAsClause(SyntaxFactory.SimpleAsClause(type.WithoutTrivia()));
        var statement = SyntaxFactory.AccessorStatement(SyntaxKind.SetAccessorStatement, SyntaxFactory.Token(SyntaxKind.SetKeyword))
            .WithModifiers(modifiers)
            .WithParameterList(SyntaxFactory.ParameterList(SyntaxFactory.SingletonSeparatedList(parameter)));
        var assignment = SyntaxFactory.SimpleAssignmentStatement(baseProperty, SyntaxFactory.IdentifierName(valueId));
        return SyntaxFactory.SetAccessorBlock(statement, SyntaxFactory.SingletonList<StatementSyntax>(assignment), SyntaxFactory.EndSetStatement());
    }
}
