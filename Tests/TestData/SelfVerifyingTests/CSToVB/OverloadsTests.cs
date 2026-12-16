using System;
using System.Collections.Generic;
using Xunit;

public class OverloadsTestItem
{
    public string Name;
}

public class OverloadsTestComparer : IEqualityComparer<OverloadsTestItem>
{
    public bool Equals(OverloadsTestItem x, OverloadsTestItem y) => x.Name == y.Name;

    public int GetHashCode(OverloadsTestItem obj) => obj.Name.GetHashCode();

    public bool SameName(OverloadsTestItem x, object name) => Equals(x.Name, name);
}

public class OverloadsTestBase
{
    public string this[string key] => "base " + key;

    public string Describe(object value) => "base object";

    public static string Create() => "base create";
}

public class OverloadsTestDerived : OverloadsTestBase
{
    public string this[int index] => "derived " + index;

    public string Describe(int value) => "derived int";

    public static string Create(string name) => "derived " + name;

    public string DescribeText() => Describe("text");

    public string LookupText() => this["key"];

    public static string CreateDefault() => Create();
}

public class OverloadsTestNamedIndexerBase
{
    [System.Runtime.CompilerServices.IndexerName("Value")]
    public string this[string key] => "base " + key;
}

public class OverloadsTestNamedIndexerDerived : OverloadsTestNamedIndexerBase
{
    [System.Runtime.CompilerServices.IndexerName("Value")]
    public string this[int index] => "derived " + index;

    public string LookupText() => this["key"];
}

public class OverloadsTestNamedVirtualIndexerBase
{
    [System.Runtime.CompilerServices.IndexerName("Cell")]
    public virtual string this[int index] => "base " + index;
}

public class OverloadsTestNamedVirtualIndexerOverride : OverloadsTestNamedVirtualIndexerBase
{
    public override string this[int index] => "override " + index;

    public string this[string key] => this[key.Length];
}

public class OverloadsTestKeywordNamedIndexer
{
    [System.Runtime.CompilerServices.IndexerName("Property")]
    public string this[int index] => "property " + index;
}

public interface IOverloadsTestByKey
{
    string this[string key] { get; }
}

public class OverloadsTestNamedIndexerImplementation : IOverloadsTestByKey
{
    [System.Runtime.CompilerServices.IndexerName("Cell")]
    public string this[string key] => "cell " + key;
}

public class OverloadsTestKeyedGrid
{
    private string _stored = "";

    [System.Runtime.CompilerServices.IndexerName("Cell")]
    public string this[string key] { get => "grid " + key + _stored; set => _stored = value; }
}

public class OverloadsTestNumberedLeaf : OverloadsTestKeyedGrid
{
    public string this[double d] => "leaf " + d;

    public string ReadThroughThis() => this["a"];

    public string ReadThroughBase() => base["b"];

    public void Write(string value) => this["c"] = value;

    public static string ReadConditional(OverloadsTestNumberedLeaf leaf) => leaf?["d"];
}

public interface IOverloadsTestCellIndex
{
    [System.Runtime.CompilerServices.IndexerName("Cell")]
    string this[int index] { get; }
}

public interface IOverloadsTestRowKey
{
    [System.Runtime.CompilerServices.IndexerName("Row")]
    string this[string key] { get; }
}

public interface IOverloadsTestCellAndRow : IOverloadsTestCellIndex, IOverloadsTestRowKey { }

public class OverloadsTestCellAndRow : IOverloadsTestCellAndRow
{
    [System.Runtime.CompilerServices.IndexerName("Cell")]
    public string this[int index] => "cell " + index;

    [System.Runtime.CompilerServices.IndexerName("Cell")]
    public string this[string key] => "row " + key;
}

public class OverloadsTestPrivateIndexerLeaf : OverloadsTestKeyedGrid
{
    private string this[double d] => "private " + d;

    public string ReadPrivate() => this[1.5];
}

public class OverloadsTestLonePrivateIndexer
{
    private string this[int i] => "lone " + i;

    public string ReadPrivate() => this[1];
}

public class OverloadsTestItemTable
{
    public string this[int i] => "table " + i;
}

public class OverloadsTestRowTable : OverloadsTestItemTable
{
    [System.Runtime.CompilerServices.IndexerName("Row")]
    public new string this[int i] => "row " + i;

    [System.Runtime.CompilerServices.IndexerName("Row")]
    public string this[string key] => "row " + key;
}

public class OverloadsTestMixedAccessIndexers
{
    public string this[int i] => "public " + i;
    private string this[string s] => "private " + s;

    public string ReadPrivate() => this["a"];
}

public class OverloadsTestPrivateIndexerOverloadingInherited : OverloadsTestItemTable
{
    private string this[string s] => "private " + s;

    public string ReadBoth() => this[1] + " " + this["a"];
}

public interface IOverloadsTestByNumber
{
    string this[int i] { get; }
}

public class OverloadsTestExplicitIndexersBesideDefaultProperty : IOverloadsTestByNumber, IOverloadsTestByKey
{
    string IOverloadsTestByNumber.this[int i] => "explicit number " + i;
    string IOverloadsTestByKey.this[string key] => "explicit key " + key;

    public string this[double d] => "public " + d;
}

public class OverloadsTestExplicitIndexersOnly : IOverloadsTestByNumber, IOverloadsTestByKey
{
    string IOverloadsTestByNumber.this[int i] => "explicit number " + i;
    string IOverloadsTestByKey.this[string key] => "explicit key " + key;
}

public interface IOverloadsTestBase
{
    string Run(int i);
}

public interface IOverloadsTestDerived : IOverloadsTestBase
{
    string Run(string s);
}

public class OverloadsTestRunner : IOverloadsTestDerived
{
    public string Run(int i) => "int";

    public string Run(string s) => "string";
}

public class OverloadsTests
{
    [Fact]
    public void ComparerEqualsKeepsObjectEquals()
    {
        var comparer = new OverloadsTestComparer();
        Assert.True(comparer.Equals(new OverloadsTestItem { Name = "a" }, new OverloadsTestItem { Name = "a" }));
        Assert.True(comparer.SameName(new OverloadsTestItem { Name = "a" }, "a"));
    }

    [Fact]
    public void BaseMethodStaysCallable() => Assert.Equal("base object", new OverloadsTestDerived().DescribeText());

    [Fact]
    public void BaseIndexerStaysCallable() => Assert.Equal("base key", new OverloadsTestDerived().LookupText());

    [Fact]
    public void BaseNamedIndexerStaysCallable()
    {
        var derived = new OverloadsTestNamedIndexerDerived();
        Assert.Equal("base key", derived.LookupText());
        Assert.Equal("derived 1", derived[1]);
    }

    [Fact]
    public void NamedIndexerKeepsItsName() => Assert.NotNull(typeof(OverloadsTestNamedIndexerBase).GetProperty("Value"));

    [Fact]
    public void OverrideOfNamedIndexerIsCalledThroughBase()
    {
        var derived = new OverloadsTestNamedVirtualIndexerOverride();
        OverloadsTestNamedVirtualIndexerBase grid = derived;
        Assert.Equal("override 1", grid[1]);
        Assert.Equal("override 3", derived["abc"]);
    }

    [Fact]
    public void KeywordNamedIndexerKeepsItsName()
    {
        var indexer = new OverloadsTestKeywordNamedIndexer();
        Assert.Equal("property 1", indexer[1]);
        Assert.NotNull(typeof(OverloadsTestKeywordNamedIndexer).GetProperty("Property"));
    }

    [Fact]
    public void NamedIndexerImplementsInterfaceIndexer()
    {
        IOverloadsTestByKey byKey = new OverloadsTestNamedIndexerImplementation();
        Assert.Equal("cell a", byKey["a"]);
    }

    [Fact]
    public void InheritedIndexerWithAnotherNameIsCalled()
    {
        var leaf = new OverloadsTestNumberedLeaf();
        Assert.Equal("grid a", leaf.ReadThroughThis());
        Assert.Equal("grid b", leaf.ReadThroughBase());
        Assert.Equal("grid d", OverloadsTestNumberedLeaf.ReadConditional(leaf));
        Assert.Equal("leaf 2", leaf[2]);
        leaf.Write("!");
        Assert.Equal("grid e!", leaf["e"]);
    }

    [Fact]
    public void IndexersOfInterfacesWithDifferentNamesAreCalled()
    {
        IOverloadsTestCellAndRow both = new OverloadsTestCellAndRow();
        Assert.Equal("cell 1", both[1]);
        Assert.Equal("row a", both["a"]);
    }

    [Fact]
    public void PrivateIndexerIsCalled()
    {
        Assert.Equal("private 1.5", new OverloadsTestPrivateIndexerLeaf().ReadPrivate());
        Assert.Equal("lone 1", new OverloadsTestLonePrivateIndexer().ReadPrivate());
    }

    [Fact]
    public void NewIndexerWithAnotherNameHidesBaseOne()
    {
        var rows = new OverloadsTestRowTable();
        OverloadsTestItemTable table = rows;
        Assert.Equal("row 1", rows[1]);
        Assert.Equal("row a", rows["a"]);
        Assert.Equal("table 1", table[1]);
    }

    [Fact]
    public void PrivateIndexerBesideDefaultPropertyIsCalled()
    {
        var mixed = new OverloadsTestMixedAccessIndexers();
        Assert.Equal("public 1", mixed[1]);
        Assert.Equal("private a", mixed.ReadPrivate());
        Assert.Equal("table 1 private a", new OverloadsTestPrivateIndexerOverloadingInherited().ReadBoth());
    }

    [Fact]
    public void ExplicitIndexerImplementationsBesideDefaultPropertyAreCalled()
    {
        var mixed = new OverloadsTestExplicitIndexersBesideDefaultProperty();
        Assert.Equal("public 1.5", mixed[1.5]);
        Assert.Equal("explicit number 1", ((IOverloadsTestByNumber)mixed)[1]);
        Assert.Equal("explicit key a", ((IOverloadsTestByKey)mixed)["a"]);
        var explicitOnly = new OverloadsTestExplicitIndexersOnly();
        Assert.Equal("explicit number 1", ((IOverloadsTestByNumber)explicitOnly)[1]);
        Assert.Equal("explicit key a", ((IOverloadsTestByKey)explicitOnly)["a"]);
    }

    [Fact]
    public void BaseStaticMethodStaysCallable() => Assert.Equal("base create", OverloadsTestDerived.CreateDefault());

    [Fact]
    public void BaseInterfaceMethodStaysCallable()
    {
        IOverloadsTestDerived runner = new OverloadsTestRunner();
        Assert.Equal("int", runner.Run(1));
        Assert.Equal("string", runner.Run("s"));
    }
}
