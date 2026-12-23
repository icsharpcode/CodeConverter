using System;
using Xunit;

public class InheritedOptionalParameterTests
{
    public enum Mode { Fast = 1, Safe = 2 }

    public interface IDocument
    {
        string Close(bool force = true, Mode mode = Mode.Safe, string reason = null);
    }

    public class Base
    {
        public virtual int Size(int width = 3, int height = 4) => width * height;
    }

    public class Document : Base, IDocument
    {
        public string Close(bool force, Mode mode, string reason) => force + " " + mode + " " + (reason ?? "none");
        public override int Size(int width, int height) => width + height;
    }

    public class ExplicitDocument : IDocument
    {
        string IDocument.Close(bool force, Mode mode, string reason) => "explicit " + force + " " + mode;
    }

    [Fact]
    public static void ImplementingAndOverridingMembersKeepTheDefaults()
    {
        IDocument document = new Document();
        Base sized = new Document();
        IDocument explicitDocument = new ExplicitDocument();

        Assert.Equal("True Safe none", document.Close());
        Assert.Equal(7, sized.Size());
        Assert.Equal("explicit True Safe", explicitDocument.Close());
    }
}
