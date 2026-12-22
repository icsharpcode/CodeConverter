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

    private static bool TryTake(ref int remaining, out string taken)
    {
        taken = remaining > 0 ? "ab" : null;
        return remaining-- > 0;
    }

    private static int LengthOfTaken(int remaining, object Taken, string TEXT)
    {
        int length = 0;
        while (TryTake(ref remaining, out var taken)) length += taken.Length;
        if (Taken is string text) length += text.Length;
        System.Func<string, int> measure = Text => Text.Length;
        return length + (from Remaining in new[] { 1, 2 } select Remaining).Sum() + measure(TEXT);
    }

    [Fact]
    public void VariableDeclaredInAnExpressionNamedLikeParameterIsALocal()
    {
        Assert.Equal(4 + 3 + 3 + 1, LengthOfTaken(2, "abc", "d"));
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
