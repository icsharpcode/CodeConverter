using System;
using Xunit;

public class ExpressionBodiedMemberTests
{
    public class Counter
    {
        private int total;
        public Counter(int start) => total = start;
        public int Total => total;
        public int Offset { set => total -= value; }
        public void Add(int i) => total += i;
        public void Increment() => total++;
        public void AddThroughNewObject() => new Adder(this).Add();
        public void Fail() => throw new InvalidOperationException();
    }

    public class Adder
    {
        private readonly Counter counter;
        public Adder(Counter counter) => this.counter = counter;
        public void Add() => counter.Add(100);
    }

    [Fact]
    public static void VoidExpressionBodiesRunAsStatements()
    {
        var counter = new Counter(1);
        counter.Add(20);
        counter.Increment();
        counter.Offset = 2;
        counter.AddThroughNewObject();

        Assert.Equal(120, counter.Total);
        Assert.Throws<InvalidOperationException>(() => counter.Fail());
    }
}
