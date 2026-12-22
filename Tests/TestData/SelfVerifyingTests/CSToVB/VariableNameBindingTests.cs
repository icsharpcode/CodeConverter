using System.IO;
using System.Linq;
using Xunit;

public class Icon
{
    public static Icon FromHandle(int h) { return new Icon(); }
}

public class Item<T>
{
    public static Item<T> Create() { return new Item<T>(); }
    public static Item<T>[] All() { return new[] { new Item<T>(), new Item<T>() }; }
}

public class Entry
{
    public static Entry[] All() { return new[] { new Entry(), new Entry(), new Entry() }; }
}

public class VariableNamesThatMeanSomethingElseInVisualBasic
{
    private int Month() { return -1; }

    [Fact]
    public void LoopVariableNamedLikeMethodIsALocal()
    {
        int sum = 0;
        for (int month = 1; month <= 12; month++) sum += month;
        foreach (var month in new[] { 1, 2 }) sum += month;
        Assert.Equal(81, sum);
    }

    private static int SumBelow(int Count, int[] Extras)
    {
        int sum = 0;
        for (int count = 0; count < 3; count++) sum += count;
        foreach (var extras in Extras) sum += extras;
        foreach (var sumBelow in Extras) sum += sumBelow;
        return sum + Count + Extras.Length;
    }

    [Fact]
    public void VariableOfStatementWithoutBlockNamedLikeParameterOrMethodIsALocal()
    {
        Assert.Equal(3 + 2 * 30 + 10 + 2, SumBelow(10, new[] { 10, 20 }));
    }

    private static int RenamedBesideTakenName(int I)
    {
        int lI = 100;
        int sum = 0;
        for (int i = 0; i < 3; i++) sum += i;
        return sum + lI + I;
    }

    private static int RenamedBesideTakenNameInLoop(string name, string[] Names)
    {
        int lName = 5;
        foreach (string Name in Names) lName += Name.Length;
        return lName + name.Length;
    }

    [Fact]
    public void RenamedVariableDoesNotTakeANameInUse()
    {
        Assert.Equal(3 + 100 + 10, RenamedBesideTakenName(10));
        Assert.Equal(5 + 2 + 3 + 1, RenamedBesideTakenNameInLoop("a", new[] { "ab", "abc" }));
    }

    private static int SiblingLoopsAroundLocal(int[] first, int[] second)
    {
        int sum = 0;
        foreach (var item in first) { sum += item; }
        int Item = 5;
        foreach (var item in second) { sum += item + Item; }
        return sum;
    }

    private static int SiblingBlocksAroundLocal()
    {
        int sum = 0;
        { int abc = 1; sum += abc; }
        int Abc = 5;
        { int ABC = 2; sum += ABC + Abc; }
        return sum;
    }

    [Fact]
    public void VariablesOfSiblingScopesAroundALocalStayDistinct()
    {
        Assert.Equal(1 + (2 + 5) + (3 + 5), SiblingLoopsAroundLocal(new[] { 1 }, new[] { 2, 3 }));
        Assert.Equal(1 + 2 + 5, SiblingBlocksAroundLocal());
    }

    private string log = "";

    private void Order(int k)
    {
        switch (k) {
            case 1:
                var order = k + 1;
                var pair = (order, k);
                log += new { order, k }.ToString() + nameof(order) + pair.order;
                Order(2);
                break;
            default:
                log += "again";
                break;
        }
    }

    private void Reader()
    {
        using (var reader = new StringReader("a")) log += new { reader.ReadToEnd().Length, isNull = reader == null }.ToString();
        foreach (var reader in new[] { 1, 2 }) log += new { reader }.ToString();
    }

    private int Total
    {
        set {
            switch (value) {
                case 1:
                    var total = value;
                    log += new { total }.ToString();
                    break;
            }
        }
    }

    private class Holder<Entry>
    {
        public string Describe(Entry[] entries)
        {
            string result = typeof(Entry).Name;
            foreach (Entry entry in entries) result += new { entry }.ToString();
            return result;
        }
    }

    private class Node<Value>
    {
        private Value value;
        public Node(Value value) { this.value = value; }
        public Value Get() { return value; }
    }

    private void Add<T>(T x)
    {
        var add = log.Length;
        if (add < 3) { log += x.ToString(); Add<T>(x); }
    }

    private void Item(int k)
    {
        foreach (var item in new[] { k }) { log += new[] { 1, 2, 2 }.Count(Item => Item == item).ToString(); }
    }

    [Fact]
    public void VariableOfBlockNamedLikeMemberWithoutReturnValueOrTypeParameter()
    {
        Assert.Equal(4, new Node<int>(4).Get());
        Add<int>(7);
        Item(2);
        Assert.Equal("7772", log);
    }

    [Fact]
    public void VariableNamedLikeMemberWithoutReturnValueOrTypeParameterKeepsItsName()
    {
        Order(1);
        Reader();
        Total = 1;
        Assert.Equal("{ order = 2, k = 1 }order2again{ Length = 1, isNull = False }{ reader = 1 }{ reader = 2 }{ total = 1 }", log);
        Assert.Equal("Int32{ entry = 3 }", new Holder<int>().Describe(new[] { 3 }));
    }

    private int position = 1000;

    private int LoopsReusingNameOfField(string text)
    {
        int total = 0;
        for (int position = 0; position < text.Length && text[position] == ' '; position++) total++;
        for (int position = 0; position < text.Length; position++) total += position;
        foreach (var month in text.Split(',')) { if (int.TryParse(month, out int day)) total += day; }
        foreach (var day in new[] { 100, 200 }) total += day;
        return total + this.position;
    }

    [Fact]
    public void LoopVariableNamedLikeAnEarlierLoopsVariableAndAField()
    {
        Assert.Equal(2 + (0 + 1 + 2 + 3) + 7 + 300 + 1000, LoopsReusingNameOfField("  7,"));
    }

    [Fact]
    public void VariableNamedLikeTypeInItsInitializer()
    {
        var icon = Icon.FromHandle(1);
        Icon typedIcon = Icon.FromHandle(2);
        int entries = 0;
        foreach (var entry in Entry.All()) entries++;
        foreach (Entry entry in Entry.All()) entries++;
        Assert.NotNull(icon);
        Assert.NotNull(typedIcon);
        Assert.Equal(6, entries);
    }

    [Fact]
    public void VariableNamedLikeATypeItIsNot()
    {
        var path = Path.Combine("a", "b");
        string directory = Path.GetDirectoryName(path);
        var stream = nameof(Stream);
        var diagnostics = System.Diagnostics.Stopwatch.StartNew();
        int files = 0;
        foreach (var file in Path.GetInvalidPathChars()) files++;
        using (var textReader = TextReader.Null) files += textReader.Peek();
        Assert.Equal("a", directory);
        Assert.Equal("Stream", stream);
        Assert.True(diagnostics.IsRunning);
        Assert.Equal(Path.GetInvalidPathChars().Length - 1, files);
    }

    [Fact]
    public void VariableNamedLikeTypeInItsNameOf()
    {
        var icon = nameof(Icon);
        string entry = nameof(Entry);
        Assert.Equal("IconEntry", icon + entry);
    }

    [Fact]
    public void VariableNamedLikeGenericTypeInItsInitializer()
    {
        var item = Item<int>.Create();
        int items = 0;
        foreach (var other in Item<int>.All()) items++;
        foreach (var item2 in Item<string>.All()) items++;
        Assert.NotNull(item);
        Assert.Equal(4, items);
    }

    [Fact]
    public void LoopsAfterQueryWithSameName()
    {
        var numbers = new[] { 1, 6, 7 };
        var res = from n in numbers where n > 5 select n;
        int sum = 0;
        foreach (var n in res) sum += n;
        foreach (int n in res) sum += n;
        Assert.Equal(26, sum);
    }
}
