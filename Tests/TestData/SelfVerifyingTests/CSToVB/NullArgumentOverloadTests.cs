using Xunit;

public static class NullArgumentExtensions
{
    public static string E(this string s, System.DateTime d) { return "DateTime"; }
    public static string E(this string s, object o) { return "object"; }
}

public interface INullArgumentTaker<T>
{
    string Take(T x, string y);
}

public interface INullArgumentTakerOfIntAndObject : INullArgumentTaker<int>, INullArgumentTaker<object>
{
}

public class NullArgumentMarkerAttribute : System.Attribute
{
    public string Chosen;
    public NullArgumentMarkerAttribute(int i) { Chosen = "int"; }
    public NullArgumentMarkerAttribute(object o) { Chosen = "object"; }
    public NullArgumentMarkerAttribute(string s, System.Type t) { Chosen = "string, Type"; }
    public NullArgumentMarkerAttribute(int i, params string[] values) { Chosen = "int, params"; }
}

public class NullArgumentOverloadTests
{
    [NullArgumentMarker(null)]
    public class MarkedWithNull { }

    [NullArgumentMarker(null, null)]
    public class MarkedWithTwoNulls { }

    public class Target
    {
        public string Chosen;
        public Target(int i) { Chosen = "int"; }
        public Target(object o) { Chosen = "object"; }
        public Target(string s, string t) : this(null) { }
        public static string F(int i) { return "int"; }
        public static string F(object o) { return "object"; }
        public static string N(int i) { return "int"; }
        public static string N(int? i) { return "int?"; }
        public static string G(int? i, string s) { return "int?"; }
        public static string G(object o, string s) { return "object"; }
        public static string H(string s) { return "string"; }
        public static string H(object o) { return "object"; }
        public string this[int i] { get { return "int"; } }
        public string this[object o] { get { return "object"; } }
        public static string P(int i) { return "int"; }
        public static string P(params int[] values) { return values == null ? "null array" : "params"; }
        public static string OneElement(params string[] values) { return values == null ? "null array" : "one element"; }
        public static string X(params string[] values) { return "params"; }
        public static string X(string s, int i) { return "int"; }
        public static string T((string, int) t) { return "string"; }
        public static string T((int, int) t) { return "int"; }
        public static string TwoNulls(string s, int i) { return "string, int"; }
        public static string TwoNulls(object o, string s) { return "object, string"; }
        public Target(string s, string t, string u) { Chosen = "string, string, string"; }
        public Target(string s, string t, int i) { Chosen = "string, string, int"; }
        public Target(int i, string s, string t, string u) { Chosen = "int, 3 strings"; }
        public Target(object o, string s, string t, string u) { Chosen = "object, 3 strings"; }
        public Target(string s, string t, string u, string v, string w) { Chosen = "5 strings"; }
        public Target(int i, string t, string u, string v, string w) { Chosen = "int first"; }
        public Target(string s, int i, string u, string v, string w) { Chosen = "int second"; }
        public static string LastNeedsCast(string s, string t) { return "string"; }
        public static string LastNeedsCast(string s, int i) { return "int"; }
        public static string FirstNeedsCast(int i, string s, string t) { return "int"; }
        public static string FirstNeedsCast(object o, string s, string t) { return "object"; }
        public static string BothNeedCast(string s, string t, string u, string v) { return "string"; }
        public static string BothNeedCast(int i, string t, string u, string v) { return "int first"; }
        public static string BothNeedCast(string s, int i, string u, string v) { return "int second"; }
        public static string Expanded(params string[] values) { return "params"; }
        public static string Expanded(string s, string t, int i, int j) { return "int"; }
        public event System.EventHandler Raised;
        public void Raise() { Raised?.Invoke(this, null); }
    }

    public class Box
    {
        public string Passed;
        public Box(object o) { Passed = o.GetType().Name; }
        public Box(string s) { Passed = "string constructor"; }
        public Box(int i) { Passed = "int constructor"; }
    }

    public class Chain
    {
        public Chain Next;
        public string Pick(int i) { return "int"; }
        public string Pick(object o) { return "object"; }
    }

    public class TupleBox
    {
        public string Chosen;
        public TupleBox((int, int) pair) { Chosen = "int, int"; }
        public TupleBox((object, long) pair) { Chosen = "object, long"; }
    }

    public class Taker : INullArgumentTakerOfIntAndObject
    {
        public string Take(int x, string y) { return "int"; }
        public string Take(object x, string y) { return "object"; }
    }

    public class Bag : System.Collections.IEnumerable
    {
        public string Last;
        public void Add(int i) { Last = "int"; }
        public void Add(object o) { Last = "object"; }
        public System.Collections.IEnumerator GetEnumerator() { return null; }
    }

    public class Generic<T>
    {
        public string Add(T x) { return "T"; }
        public string Add(object o) { return "object"; }
    }

    public class Derived : Target
    {
        public Derived() : base(null) { }
    }

    [Fact]
    public static void NullPicksTheSameOverloadAsInCSharp()
    {
        var instance = new Target("a", "b");
        Assert.Equal("object", instance.Chosen);
        Assert.Equal("object", new Derived().Chosen);
        Assert.Equal("object", Target.F(null));
        Assert.Equal("object", Target.F(o: null));
        Assert.Equal("object", Target.F((null)));
        Assert.Equal("int?", Target.N(null));
        Assert.Equal("object", instance[null]);
        Assert.Equal("null array", Target.P(null));
        Assert.Equal("object", new Bag { null }.Last);
        Assert.Equal("object", new Generic<int>().Add(null));
        Assert.Equal("object", "s".E(null));
    }

    [Fact]
    public static void NullForgivenPicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("object", Target.F(null!));
        Assert.Equal("object", Target.F((null!)));
        Assert.Equal("object", Target.F((null)!));
        Assert.Equal("object", Target.F(default(object)!));
        Assert.Equal("object", new Target(null!).Chosen);
        Assert.Equal("string", Target.T((null!, 1)));
        Assert.Equal("string", Target.T((null, 1)!));
        Assert.Equal("object", new Bag { null! }.Last);
        Assert.Equal("object", "s".E(null!));
    }

    [Fact]
    public static void NullInConstructorCallPicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("object", new Target(null).Chosen);
        Assert.Equal("object", new Target((object)1).Chosen);
        Assert.Equal("object", new Target((long)1).Chosen);
        Assert.Equal("int", new Target((int)1L).Chosen);
    }

    [Fact]
    public static void CastOfCastInConstructorCallPicksTheSameOverloadAsInCSharp()
    {
        object text = "x";
        long number = 1;
        Assert.Equal("String", new Box((object)(string)text).Passed);
        Assert.Equal("Int32", new Box((object)(int)number).Passed);
        Assert.Equal("string constructor", new Box((string)text).Passed);
    }

    [Fact]
    public static void NullAfterConditionalAccessesPicksTheSameOverloadAsInCSharp()
    {
        var first = new Chain { Next = new Chain() };
        Assert.Equal("object", first?.Next?.Pick(null));
    }

    [Fact]
    public static void SeveralNullsPickTheSameOverloadAsInCSharp()
    {
        Assert.Equal("string, string, string", new Target(null, null, null).Chosen);
        Assert.Equal("object, 3 strings", new Target(null, null, null, null).Chosen);
        Assert.Equal("5 strings", new Target(null, null, null, null, null).Chosen);
        Assert.Equal("string", Target.LastNeedsCast(null, null));
        Assert.Equal("object, string", Target.TwoNulls(null, null));
        Assert.Equal("object", Target.FirstNeedsCast(null, null, null));
        Assert.Equal("string", Target.BothNeedCast(null, null, null, null));
        Assert.Equal("params", Target.Expanded("a", null, null, null));
    }

    [Fact]
    public static void NullWhereRoslynFindsNoParameterPicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("params", Target.X("a", null));
        Assert.Equal("one element", Target.OneElement(default(string)));
        Assert.Equal("null array", Target.OneElement(null));
        Assert.Equal("string", Target.T((null, 1)));
        var instance = new Target(1);
        object args = "not raised";
        instance.Raised += (sender, e) => args = e;
        instance.Raise();
        Assert.Null(args);
    }

    [Fact]
    public static void NullInAttributePicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("object", ((NullArgumentMarkerAttribute)System.Attribute.GetCustomAttribute(typeof(MarkedWithNull), typeof(NullArgumentMarkerAttribute))).Chosen);
        Assert.Equal("string, Type", ((NullArgumentMarkerAttribute)System.Attribute.GetCustomAttribute(typeof(MarkedWithTwoNulls), typeof(NullArgumentMarkerAttribute))).Chosen);
    }

    [Fact]
    public static void CastBesideNullInTuplePassedToConstructorPicksTheSameOverloadAsInCSharp()
    {
        int number = 1;
        Assert.Equal("object, long", new TupleBox((null, (long)number)).Chosen);
    }

    [Fact]
    public static void NullForTypeParameterOfInterfaceInheritedTwicePicksTheSameOverloadAsInCSharp()
    {
        INullArgumentTakerOfIntAndObject taker = new Taker();
        Assert.Equal("object", taker.Take(null, "a"));
    }

    [Fact]
    public static void NullPassedToExtensionMethodPicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("extension in namespace", NullArgumentExtensionUsage.User.Run());
    }

    [Fact]
    public static void NullPassedToCallThatIsTheReceiverOfAMemberAccess()
    {
        Assert.Equal(2, string.Join(",", "a", (string)null).Length);
        Assert.Equal("string", Target.H(default).ToString());
    }

    [Fact]
    public static void NullWithoutValueTypeAlternativeIsUnchanged()
    {
        Assert.Equal("int?", Target.G(null, null));
        Assert.Equal("string", Target.H(null));
    }
}

namespace NullArgumentExtensionsInNamespace
{
    public static class StringExtensions
    {
        public static string Skip(this string s, object o) { return "extension in namespace"; }
    }
}

namespace NullArgumentExtensionUsage
{
    using NullArgumentExtensionsInNamespace;

    /// <summary>VB imports System.Linq for the whole project, and with it Enumerable.Skip, which this file can't see in C#</summary>
    public class User
    {
        public static string Run() { return "abc".Skip(null); }
    }
}
