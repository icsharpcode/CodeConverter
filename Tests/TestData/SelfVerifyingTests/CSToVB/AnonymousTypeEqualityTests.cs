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

    [Fact]
    public static void QueryMatchesCompositeAnonymousKeys()
    {
        var left = new[] { 1, 2, 3 };
        var right = new[] { 3, 4 };

        var joined = (from l in left
                      join r in right on new { Even = l % 2 == 0, Small = l < 3 } equals new { Even = r % 2 == 0, Small = r < 3 }
                      select l).Count();
        var grouped = (from n in left.Concat(left)
                       group n by new { n, Odd = n % 2 == 1 } into g
                       select g.Count()).ToList();

        Assert.Equal(1, joined);
        Assert.Equal(new[] { 2, 2, 2 }, grouped);
    }

    public class Movie
    {
        public string Title { get; set; }
        public string Genre { get; set; }
    }

    [Fact]
    public static void FieldNamedAfterItsValueStaysAKey()
    {
        var movies = new[] {
            new Movie { Title = "A", Genre = "Drama" },
            new Movie { Title = "B", Genre = "Drama" },
            new Movie { Title = "A", Genre = "Drama" }
        };

        var groups = (from m in movies group m by new { Title = m.Title, m.Genre } into g select g.Count()).ToList();
        var caseDiffers = movies.Select(m => new { title = m.Title }).Distinct().ToList();

        Assert.Equal(new[] { 2, 1 }, groups);
        Assert.Equal(2, caseDiffers.Count);
        Assert.NotNull(caseDiffers[0].GetType().GetProperty("title"));
    }

    [Fact]
    public static void GroupKeyFieldKeepsItsName()
    {
        var movies = new[] { new Movie { Title = "A", Genre = "Drama" }, new Movie { Title = "B", Genre = "Comedy" } };

        var named = (from m in movies group m by m.Genre into g select new { Key = g.Key, Count = g.Count() }).ToList();
        var inferred = (from m in movies group m by m.Genre into g select new { g.Key }).ToList();

        Assert.Equal("Drama", named[0].Key);
        Assert.Equal("Comedy", inferred[1].Key);
    }

    [Fact]
    public static void ConditionalAccessFieldStaysAKey()
    {
        var movies = new[] { new Movie { Title = "A" }, new Movie { Title = "A" }, null };

        var distinct = movies.Select(m => new { Title = m?.Title }).Distinct().Count();
        var inferred = movies.Select(m => new { m?.Title }).Distinct().Count();

        Assert.Equal(2, distinct);
        Assert.Equal(2, inferred);
    }
}
