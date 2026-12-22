using System.Collections.Generic;
using System.Linq;
using Xunit;

public class AnonymousTypeEqualityTests
{
    [Fact]
    public static void AnonymousObjectsWithEqualValuesAreEqual()
    {
        var first = new { X = 1, Y = "a" };
        var second = new { X = 1, Y = "a" };

        Assert.True(first.Equals(second));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public static void GroupByAnonymousKeyGroupsEqualValues()
    {
        var numbers = new[] { 1, 2, 3, 4 };

        var groups = numbers.GroupBy(n => new { Even = n % 2 == 0 }).Count();
        var distinct = numbers.Select(n => new { Even = n % 2 == 0 }).Distinct().Count();

        Assert.Equal(2, groups);
        Assert.Equal(2, distinct);
    }

    [Fact]
    public static void AnonymousObjectFindsItsDictionaryEntry()
    {
        var x = 1;
        var counts = new Dictionary<object, int> { [new { x, Name = "a" }] = 5 };

        Assert.Equal(5, counts[new { x, Name = "a" }]);
    }
}
