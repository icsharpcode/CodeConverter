namespace ICSharpCode.CodeConverter.Common;

public enum TokenContext
{
    Global,
    InterfaceOrModule,
    Local,
    MemberInModule,
    MemberInClass,
    MemberInStruct,
    MemberInInterface,
    MemberInProperty,
    TypeInType,
    TypeInInterface
}