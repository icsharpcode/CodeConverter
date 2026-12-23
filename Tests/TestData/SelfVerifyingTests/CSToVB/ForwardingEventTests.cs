using System;
using Xunit;

public class ForwardingEventTests
{
    public class Base
    {
        public event EventHandler Changed;
        public void RaiseChanged() { Changed?.Invoke(this, EventArgs.Empty); }
    }

    public class Forwarding : Base
    {
        public event EventHandler Updated { add { Changed += value; } remove { Changed -= value; } }
    }

    [Fact]
    public static void HandlerAddedThroughForwardingEventIsCalledByTheInheritedEvent()
    {
        var forwarding = new Forwarding();
        var calls = 0;
        forwarding.Updated += (sender, e) => calls++;

        forwarding.RaiseChanged();

        Assert.Equal(1, calls);
    }

    public class ExpressionBodied
    {
        private readonly Base inner = new Base();
        private Action store;
        public event EventHandler Changed { add => inner.Changed += value; remove => inner.Changed -= value; }
        public event Action Stored { add => store += value; remove => store -= value; }
        public void Raise() { inner.RaiseChanged(); store(); }
    }

    [Fact]
    public static void ExpressionBodiedAccessorsAddToAndRemoveFromTheExistingHandlers()
    {
        var log = "";
        EventHandler changed = (sender, e) => log = log + "c";
        Action first = () => log = log + "1";
        Action second = () => log = log + "2";
        var target = new ExpressionBodied();
        target.Changed += changed;
        target.Stored += first;
        target.Stored += second;

        target.Raise();
        target.Changed -= changed;
        target.Stored -= first;
        target.Raise();

        Assert.Equal("c122", log);
    }
}
