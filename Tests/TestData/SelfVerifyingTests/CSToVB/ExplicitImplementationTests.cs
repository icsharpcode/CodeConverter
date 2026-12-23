using Xunit;

public class ExplicitImplementationTests
{
    public interface ICaption
    {
        string Title { get; }
        string Describe();
    }

    public class Base
    {
        public string Title { get; set; }
        protected string Describe() { return "Base:" + Title; }
    }

    public class Derived : Base, ICaption
    {
        string ICaption.Title { get { return Title; } }
        string ICaption.Describe() { return Describe(); }
        public void Rename(string title) { this.Title = title; }
    }

    public class Equatable : System.IEquatable<Equatable>
    {
        bool System.IEquatable<Equatable>.Equals(Equatable other) { return Equals((object)other); }
    }

    [Fact]
    public static void ExplicitEqualsCallsObjectEquals()
    {
        var value = new Equatable();
        System.IEquatable<Equatable> equatable = value;
        Assert.True(equatable.Equals(value));
        Assert.False(equatable.Equals(new Equatable()));
    }

    [Fact]
    public static void ExplicitImplementationReachesBaseMemberWithSameName()
    {
        var derived = new Derived();
        derived.Rename("t");
        ICaption caption = derived;
        Assert.Equal("t", caption.Title);
        Assert.Equal("Base:t", caption.Describe());
    }

    public interface IIndexed
    {
        int this[int i] { get; }
    }

    public class IndexedBase
    {
        public virtual int this[int i] { get { return i; } }
    }

    public class Indexed : IndexedBase, IIndexed
    {
        int IIndexed.this[int i] { get { return -i; } }
        public int Use() { return this[1]; }
    }

    [Fact]
    public static void ExplicitIndexerKeepsTheInheritedDefaultPropertyReachable()
    {
        var indexed = new Indexed();

        Assert.Equal(1, indexed.Use());
        Assert.Equal(-1, ((IIndexed)indexed)[1]);
    }

}
