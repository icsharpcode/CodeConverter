using System;
using Xunit;

public class NewModifierTests
{
    public class Base
    {
        public int Field = 1;
        public event EventHandler Changed;
        public int RaiseBaseChanged() { var calls = 0; Changed += (s, e) => calls++; Changed?.Invoke(this, EventArgs.Empty); return calls; }
    }

    public class Hiding : Base
    {
        public new int Field = 2;
        public new event EventHandler Changed;
        public bool HasChangedHandler() { return Changed != null; }
    }

    [Fact]
    public static void NewFieldHidesTheInheritedField()
    {
        var hiding = new Hiding();

        Assert.Equal(2, hiding.Field);
        Assert.Equal(1, ((Base)hiding).Field);
    }

    [Fact]
    public static void NewEventIsSeparateFromTheInheritedEvent()
    {
        var hiding = new Hiding();
        hiding.Changed += (s, e) => { };

        Assert.True(hiding.HasChangedHandler());
        Assert.Equal(1, hiding.RaiseBaseChanged());
    }
}
