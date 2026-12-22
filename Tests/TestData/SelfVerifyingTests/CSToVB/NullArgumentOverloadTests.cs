using Xunit;

public static class NullArgumentExtensions
{
    public static string E(this string s, System.DateTime d) { return "DateTime"; }
    public static string E(this string s, object o) { return "object"; }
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
        public static string X(params string[] values) { return "params"; }
        public static string X(string s, int i) { return "int"; }
        public static string T((string, int) t) { return "string"; }
        public static string T((int, int) t) { return "int"; }
        public static string TwoNulls(string s, int i) { return "string, int"; }
        public static string TwoNulls(object o, string s) { return "object, string"; }
        public event System.EventHandler Raised;
        public void Raise() { Raised?.Invoke(this, null); }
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
        var target = new Target("a", "b");
        Assert.Equal("object", target.Chosen);
        Assert.Equal("object", new Derived().Chosen);
        Assert.Equal("object", Target.F(null));
        Assert.Equal("object", Target.F(o: null));
        Assert.Equal("object", Target.F((null)));
        Assert.Equal("int?", Target.N(null));
        Assert.Equal("object", target[null]);
        Assert.Equal("null array", Target.P(null));
        Assert.Equal("object", new Bag { null }.Last);
        Assert.Equal("object", new Generic<int>().Add(null));
        Assert.Equal("object", "s".E(null));
    }

    [Fact]
    public static void NullInConstructorCallPicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("object", new Target(null).Chosen);
        var target = new Target(null);
        Assert.Equal("object", target.Chosen);
        Assert.Equal("object", new Target((object)1).Chosen);
        Assert.Equal("object", new Target((long)1).Chosen);
        Assert.Equal("int", new Target((int)1L).Chosen);
    }

    [Fact]
    public static void NullWhereRoslynFindsNoParameterPicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("params", Target.X("a", null));
        Assert.Equal("string", Target.T((null, 1)));
        Assert.Equal("object, string", Target.TwoNulls(null, null));
        var target = new Target(1);
        object args = "not raised";
        target.Raised += (sender, e) => args = e;
        target.Raise();
        Assert.Null(args);
    }

    [Fact]
    public static void NullInAttributePicksTheSameOverloadAsInCSharp()
    {
        Assert.Equal("object", ((NullArgumentMarkerAttribute)System.Attribute.GetCustomAttribute(typeof(MarkedWithNull), typeof(NullArgumentMarkerAttribute))).Chosen);
        Assert.Equal("string, Type", ((NullArgumentMarkerAttribute)System.Attribute.GetCustomAttribute(typeof(MarkedWithTwoNulls), typeof(NullArgumentMarkerAttribute))).Chosen);
    }

    [Fact]
    public static void NullWithoutValueTypeAlternativeIsUnchanged()
    {
        Assert.Equal("int?", Target.G(null, null));
        Assert.Equal("string", Target.H(null));
    }
}
