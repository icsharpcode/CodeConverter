using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ICSharpCode.CodeConverter.CSharp;

public class PropertyDeclarationParameters : DeclarationParameters
{
    public AccessorListSyntax Accessors { get; }

    public PropertyDeclarationParameters(SyntaxList<AttributeListSyntax> attributes,
        TypeSyntax returnType, AccessorListSyntax accessors) : base(attributes, returnType)
    {
        Accessors = accessors;
    }
}