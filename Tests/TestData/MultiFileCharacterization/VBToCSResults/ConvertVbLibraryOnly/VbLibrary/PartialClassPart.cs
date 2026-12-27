
namespace VbLibrary
{
    /// <summary>
/// Test that partial class modifiers are added to both parts
/// </summary>
    internal partial class AClass
    {
        int[] initialAnArrayWithNonStaticInitializerReferencingOtherPart() => new int[anInt + 1];

        private int[] anArrayWithNonStaticInitializerReferencingOtherPart;
        protected int MyClassBackingFieldSetInOtherPart { get; private set; }
        protected virtual int BackingFieldSetInOtherPart { get => MyClassBackingFieldSetInOtherPart; }
    }
}