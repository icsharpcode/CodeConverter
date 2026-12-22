using Xunit;

public class InheritedVirtualMemberTests
{
    public class Base
    {
        public virtual string Name { get { return "base"; } }
        public virtual string Show(object o) { return "base " + o; }
        public virtual string Count(int i) { return "count" + i; }
        public virtual string Text(int i) { return "text" + i; }
        public virtual string Title { get { return "title"; } }
    }

    public class Middle : Base
    {
        private readonly string title = "field";
        public new string Text { get { return "property"; } }
        public string Count(ref int i) { i = 100; return "ref"; }
        public string CallCount() { int i = 3; return Count(i) + i; }
        public string CallText() { return Text(1); }
        public string Show(double d) { return "double"; }
        public string ShowDecimal() { return Show(1m); }
        public string Show(string s) { return "string, " + Show((object)s); }
        public string NameLength() { return Name + Name.Length; }
        public string ViaBase() { return base.Name; }
        public string Titles() { return Title + title; }
    }

    public class Derived : Middle
    {
        public override string Name { get { return "derived"; } }
        public override string Show(object o) { return "derived " + o; }
    }

    [Fact]
    public static void UnqualifiedCallReachesTheOverride()
    {
        Middle middle = new Derived();
        Assert.Equal("derived7", middle.NameLength());
    }

    [Fact]
    public static void UnqualifiedCallKeepsTheOverloadTheCSharpCallBindsTo()
    {
        Middle middle = new Derived();
        Assert.Equal("string, derived a", middle.Show("a"));
    }

    [Fact]
    public static void UnqualifiedCallDoesNotBindToAMemberOnlyVisualBasicWouldPick()
    {
        var middle = new Middle();
        Assert.Equal("base 1", middle.ShowDecimal());
        Assert.Equal("text1", middle.CallText());
        Assert.Equal("count33", middle.CallCount());
    }

    [Fact]
    public static void BaseCallDoesNotReachTheOverride()
    {
        Middle middle = new Derived();
        Assert.Equal("base", middle.ViaBase());
    }

    [Fact]
    public static void InheritedMemberHiddenByAFieldDifferingOnlyByCaseIsReached()
    {
        Assert.Equal("titlefield", new Middle().Titles());
    }
}
