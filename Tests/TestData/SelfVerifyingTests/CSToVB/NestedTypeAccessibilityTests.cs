using Xunit;

public class NestedTypeAccessibilityTests
{
    protected class Document
    {
        public virtual string Title => "document";
    }

    class DialogDocument : Document
    {
        public override string Title => "dialog";
    }

    [Fact]
    public static void NestedTypeWithoutModifierDerivesFromProtectedType()
    {
        Document document = new DialogDocument();

        Assert.Equal("dialog", document.Title);
    }
}
