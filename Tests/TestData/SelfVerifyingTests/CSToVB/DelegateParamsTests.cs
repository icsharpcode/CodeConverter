using Xunit;

public class DelegateParamsTests
{
    public delegate string Join(string separator, params int[] values);

    public delegate void Log(params string[] lines);

    public delegate int CountRows(params int[][] rows);

    public class Logger
    {
        public string Last;
        public event Log Logged;
        public void Write() { Logged?.Invoke("a", "b"); }
    }

    private static string JoinValues(string separator, int[] values) { return values == null ? "null" : string.Join(separator, values); }

    [Fact]
    public static void DelegateWithParamsTakesEachCallForm()
    {
        var join = new Join(JoinValues);
        var values = new[] { 3, 4 };

        Assert.Equal("1-2", join("-", 1, 2));
        Assert.Equal("3+4", join("+", values));
        Assert.Equal("", join("*"));
        Assert.Equal("5", join.Invoke(",", 5));
        Assert.Equal("null", join(",", null));
        Assert.Equal("6;7", join(separator: ";", values: new[] { 6, 7 }));
        Assert.Equal("8", join?.Invoke("-", 8));
        Assert.Equal("9-10", join("-", (9), 10));
        Assert.Equal("11", join("-", new[] { 11 }));
    }

    [Fact]
    public static void DelegateWithParamsTakesArraysAndLambdas()
    {
        var countRows = new CountRows(rows => rows.Length);
        var count = (params int[] values) => values.Length;
        var row = new[] { 1, 2 };

        Assert.Equal(2, countRows(row, row));
        Assert.Equal(3, count(1, 2, 3));
    }

    [Fact]
    public static void EventWithParamsDelegateIsRaisedWithTheArguments()
    {
        var logger = new Logger();
        logger.Logged += lines => logger.Last = string.Join(",", lines);

        logger.Write();

        Assert.Equal("a,b", logger.Last);
    }
}
