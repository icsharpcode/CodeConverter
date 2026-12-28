using Xunit;

public class OverriddenAccessorsTestBase
{
    private int _stored;
    private string _text = "";

    public virtual int Stored { get => _stored; set => _stored = value; }

    public virtual string Text { get => _text; protected set => _text = value; }

    public void SetText(string text) => Text = text;
}

public class OverriddenAccessorsTestGetterOverride : OverriddenAccessorsTestBase
{
    public override int Stored { get => base.Stored * 10; }

    public override string Text { get => "[" + base.Text + "]"; }
}

public class OverriddenAccessorsTestSetterOverride : OverriddenAccessorsTestGetterOverride
{
    public int Writes;

    public override int Stored { set { Writes++; base.Stored = value; } }
}

public class OverriddenAccessorsTests
{
    [Fact]
    public void InheritedSetterStoresInBase()
    {
        var instance = new OverriddenAccessorsTestGetterOverride { Stored = 4 };
        Assert.Equal(40, instance.Stored);
    }

    [Fact]
    public void InheritedProtectedSetterStoresInBase()
    {
        var instance = new OverriddenAccessorsTestGetterOverride();
        instance.SetText("a");
        Assert.Equal("[a]", instance.Text);
    }

    [Fact]
    public void InheritedGetterReadsTheOverride()
    {
        var instance = new OverriddenAccessorsTestSetterOverride { Stored = 2 };
        Assert.Equal(20, instance.Stored);
        Assert.Equal(1, instance.Writes);
    }
}
