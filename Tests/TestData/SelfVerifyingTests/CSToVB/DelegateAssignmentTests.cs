using System;
using Xunit;

public class DelegateAssignmentTests
{
    private static string log = "";
    private Action callback;
    private EventHandler handler;

    public event EventHandler Combined
    {
        add { handler = (EventHandler)Delegate.Combine(handler, value); }
        remove { handler = (EventHandler)Delegate.Remove(handler, value); }
    }

    private static void LogMethod() { log = log + "m"; }

    [Fact]
    public static void CompoundAssignmentCombinesAndRemovesDelegates()
    {
        log = "";
        var target = new DelegateAssignmentTests();
        Action local = () => log = log + "a";
        target.callback += local;
        target.callback += () => log = log + "b";
        target.callback += LogMethod;
        target.callback += (Action)(() => log = log + "c");
        target.callback += null;
        target.callback();
        target.callback -= local;
        target.callback -= LogMethod;
        target.callback();

        Assert.Equal("abmcbc", log);
    }

    [Fact]
    public static void PlainAssignmentInAnEventAccessorIsKept()
    {
        var target = new DelegateAssignmentTests();
        var calls = 0;
        target.Combined += (sender, e) => calls = calls + 1;
        target.Combined += (sender, e) => calls = calls + 10;

        target.handler(null, EventArgs.Empty);

        Assert.Equal(11, calls);
    }
}
