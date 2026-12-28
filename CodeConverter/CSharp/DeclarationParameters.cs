using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ICSharpCode.CodeConverter.CSharp;

public class DeclarationParameters
{
    public SyntaxList<AttributeListSyntax> Attributes { get; }
    public TypeSyntax ReturnType { get; }
    public SyntaxToken Identifier { get; }

    public DeclarationParameters(SyntaxList<AttributeListSyntax> attributes,
        TypeSyntax returnType, SyntaxToken identifier) : this(attributes, returnType)
    {
        Identifier = identifier;
    }

    public DeclarationParameters(SyntaxList<AttributeListSyntax> attributes,
        TypeSyntax returnType)
    {
        Attributes = attributes;
        ReturnType = returnType;
    }
}