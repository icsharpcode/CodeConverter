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
}
