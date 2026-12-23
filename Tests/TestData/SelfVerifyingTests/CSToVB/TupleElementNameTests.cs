using System;
using System.Linq;
using Xunit;

public class TupleElementNameTests
{
    private static (bool ok, string text) Fail() => (ok: false, text: "error");

    private static (int min, int max) Range(int a, int b) => a < b ? (a, b) : (min: b, max: a);

    [Fact]
    public void ReadsElementsByName()
    {
        var failure = Fail();
        var range = Range(5, 2);
        var literal = (count: range.min, name: failure.text);
        Assert.False(failure.ok);
        Assert.Equal("error", literal.name);
        Assert.Equal(2, literal.count);
        Assert.Equal(5, range.max);
    }

    [Fact]
    public void ReadsElementsOfAnArrayByName()
    {
        var items = new[] { (A: 1, B: "x"), (A: 2, B: "y") };
        var array = new (int A, string B)[] { (3, "z") };
        Assert.Equal(3, items.Sum(l => l.A));
        Assert.Equal("xy", string.Concat(items.Select(l => l.B)));
        Assert.Equal("z", array[0].B);
    }

    [Fact]
    public void KeepsTheNamesVisualBasicAccepts()
    {
        (int a, int A, int rest, int item1, int item5) mixed = (a: 1, A: 2, 3, item1: 4, 5);
        Assert.Equal(2, mixed.Item2);
        Assert.Equal(4, mixed.Item4);
        Assert.Equal(5, mixed.item5);
        Assert.Equal(1, mixed.a);
        mixed.A = 7;
        Assert.Equal(7, mixed.A);
        Assert.Equal(3, mixed.rest);
        (int a, int A)? optional = (8, 9);
        Assert.Equal(9, optional?.A);
    }
}
