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

    public class ClashDerived : Middle
    {
        public override string Title { get { return "override"; } }
    }

    public class Property
    {
        public virtual int Value { get { return 1; } }
    }

    public class KeywordNamedBaseUser : Property
    {
        private readonly int value = 10;
        public int Sum() { return Value + value; }
    }

    public class KeywordNamedBaseOverride : KeywordNamedBaseUser
    {
        public override int Value { get { return 2; } }
    }

    public class BackingFieldBase
    {
        public virtual int _Count { get { return 1; } }
    }

    public class BackingFieldUser : BackingFieldBase
    {
        public int Count { get; set; } = 10;
        public int Read() { return _Count; }
    }

    public class BackingFieldOverride : BackingFieldUser
    {
        public override int _Count { get { return 2; } }
    }

    public class ComputedPropertyBase
    {
        protected virtual int _Size { get { return 1; } }
    }

    public class ComputedPropertyUser : ComputedPropertyBase
    {
        public int Size { get { return 10; } }
        public int Read() { return _Size; }
    }

    public class ComputedPropertyOverride : ComputedPropertyUser
    {
        protected override int _Size { get { return 2; } }
    }

    public class OverloadInBetween : Base
    {
        protected string name = "field";
        public string Show(double d) { return "double"; }
    }

    public class OverloadInBetweenUser : OverloadInBetween
    {
        public string Read() { return Name + Show(1m) + nameof(Name); }
    }

    public class OverloadInBetweenOverride : OverloadInBetweenUser
    {
        public override string Show(object o) { return "derived " + o; }
    }

    public class ItemBase
    {
        public virtual string Item(int i) { return "method" + i; }
    }

    public class IndexerUser : ItemBase
    {
        public string this[int i] { get { return "indexer" + i; } }
        public string Read() { return Item(1) + this[2]; }
    }

    public class RestrictedAccessorUser : BackingFieldBase
    {
        public int Count { get; private set; }
        public int Read() { Count = 10; return _Count + Count; }
    }

    public class NameOfBesideMember : Base
    {
        private static string Join(string a, string b) { return a + b; }
        public string Read() { return Join(nameof(Name), Name).Trim(); }
    }

    public class NameOfBesideMemberOverride : NameOfBesideMember
    {
        public override string Name { get { return "override"; } }
    }

    [Fact]
    public static void InheritedMethodNamedLikeTheVisualBasicIndexerIsReached()
    {
        Assert.Equal("method1indexer2", new IndexerUser().Read());
    }

    [Fact]
    public static void InheritedMemberNamedLikeTheBackingFieldOfARestrictedAccessorIsReached()
    {
        Assert.Equal(11, new RestrictedAccessorUser().Read());
    }

    [Fact]
    public static void NameOfTheMemberInTheSameExpressionDoesNotStopItReachingTheOverride()
    {
        NameOfBesideMember user = new NameOfBesideMemberOverride();
        Assert.Equal("Nameoverride", user.Read());
    }

    [Fact]
    public static void MembersOfATypeBetweenThisAndTheDeclaringTypeDoNotHideTheInheritedMember()
    {
        OverloadInBetweenUser user = new OverloadInBetweenOverride();
        Assert.Equal("basederived 1Name", user.Read());
    }

    [Fact]
    public static void PropertyWithoutBackingFieldDoesNotHideAProtectedMember()
    {
        ComputedPropertyUser user = new ComputedPropertyOverride();
        Assert.Equal(2, user.Read());
    }

    [Fact]
    public static void InheritedMemberHiddenByAFieldDifferingOnlyByCaseReachesTheOverride()
    {
        Middle middle = new ClashDerived();
        Assert.Equal("overridefield", middle.Titles());
        KeywordNamedBaseUser user = new KeywordNamedBaseOverride();
        Assert.Equal(12, user.Sum());
    }

    [Fact]
    public static void InheritedMemberNamedLikeAVisualBasicBackingFieldIsReached()
    {
        Assert.Equal(1, new BackingFieldUser().Read());
        BackingFieldUser user = new BackingFieldOverride();
        Assert.Equal(2, user.Read());
    }
}
