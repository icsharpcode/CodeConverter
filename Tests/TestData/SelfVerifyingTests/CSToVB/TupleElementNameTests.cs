using System;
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
}
