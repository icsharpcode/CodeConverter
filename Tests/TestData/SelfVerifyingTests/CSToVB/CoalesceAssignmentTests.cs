using System;
using Xunit;

public class CoalesceAssignmentTests
{
    private string _name;
    private int? _count;
    private int _evaluations;

    private string Next(string value)
    {
        _evaluations++;
        return value;
    }

    [Fact]
    public void AssignsOnlyWhenNull()
    {
        _name ??= Next("first");
        _name ??= Next("second");
        Assert.Equal("first", _name);
        Assert.Equal(1, _evaluations);
    }

    [Fact]
    public void ReturnsTheValueAfterAssignment()
    {
        Assert.Equal("first", _name ??= "first");
        Assert.Equal("first", _name ??= "second");
        Assert.Equal(3, _count ??= 3);
        Assert.Equal(3, _count ??= 4);
    }

    [Fact]
    public void ReturnsTheValueFromALambda()
    {
        Func<string, string> pick = s => _name ??= s;
        Assert.Equal("first", pick("first"));
        Assert.Equal("first", pick("second"));
    }

    [Fact]
    public void GivesTheUnderlyingTypeOfANullableTarget()
    {
        int count = _count ??= 3;
        int unchanged = _count ??= 4;
        Assert.Equal(3, count);
        Assert.Equal(3, unchanged);
    }

    [Fact]
    public void WorksInLambdaAndOnLocal()
    {
        string local = null;
        local ??= "local";
        Action reset = () => _name ??= "lambda";
        reset();
        Assert.Equal("local", local);
        Assert.Equal("lambda", _name);
    }
}
