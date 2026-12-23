using System;
using System.Collections.Generic;
using Xunit;

public class InheritedTypeParameterConstraintTests
{
    public interface IFactory
    {
        T Create<T>() where T : class, new();
    }

    public abstract class Factory
    {
        public abstract TItem Make<TItem, TList>() where TItem : class, IComparable<TItem>, new() where TList : List<TItem>;
    }

    public class ItemFactory : Factory, IFactory
    {
        public override TValue Make<TValue, TValues>() => new TValue();
        T IFactory.Create<T>() => new T();
    }

    public class Item : IComparable<Item>
    {
        public int CompareTo(Item other) => 0;
    }

    [Fact]
    public static void OverridesAndExplicitImplementationsKeepTheConstraints()
    {
        Factory factory = new ItemFactory();
        IFactory explicitFactory = new ItemFactory();

        Assert.IsType<Item>(factory.Make<Item, List<Item>>());
        Assert.IsType<Item>(explicitFactory.Create<Item>());
    }
}
