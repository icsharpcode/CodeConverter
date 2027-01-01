using System;
using System.Linq;
using Xunit;

public class SwitchExpressionTests
{
    private enum Size { Small, Medium, Large }

    private static string Describe(int count) => count switch {
        < 0 => throw new ArgumentOutOfRangeException(nameof(count)),
        0 => "none",
        1 or 2 => "few",
        >= 3 and <= 9 => "some",
        _ => count.ToString()
    };

    private static object Boxed(bool exact)
    {
        return exact switch { true => 1, _ => 2.5 };
    }

    private static int Weight(Size size)
    {
        var weight = size switch {
            Size.Small => 1,
            Size.Medium => 2,
            Size.Large => 3
        };
        return weight;
    }

    [Fact]
    public void ReturnsTheValueOfTheMatchingArm()
    {
        Assert.Equal("none", Describe(0));
        Assert.Equal("few", Describe(2));
        Assert.Equal("some", Describe(9));
        Assert.Equal("10", Describe(10));
        Assert.Throws<ArgumentOutOfRangeException>(() => Describe(-1));
    }

    [Fact]
    public void ConvertsEachArmToTheTypeOfTheSwitch()
    {
        Assert.Equal(1.0, Boxed(true));
        Assert.IsType<double>(Boxed(true));
    }

    [Fact]
    public void ThrowsWhenNoArmMatches()
    {
        Assert.Equal(3, Weight(Size.Large));
        Assert.ThrowsAny<InvalidOperationException>(() => Weight((Size)7));
    }

    [Fact]
    public void WorksInALambda()
    {
        var names = new[] { 1, 2 }.Select(n => n switch { 1 => "one", _ => "other" }).ToArray();
        Assert.Equal(new[] { "one", "other" }, names);
    }

    [Fact]
    public void ConvertsEachArmStraightToTheTarget()
    {
        byte small = 7;
        var pick = 1;
        short converted = pick switch { 1 => small, _ => 2 };
        Assert.Equal((short)7, converted);
    }

    private static readonly Func<string, int> ParseDigit = text => text.Length switch { 1 => int.TryParse(text, out var digit) ? digit : -1, _ => 0 };

    [Fact]
    public void DeclaresTheVariablesOfArmsInALambda()
    {
        Assert.Equal(5, ParseDigit("5"));
        Assert.Equal(0, ParseDigit("55"));
    }
}
