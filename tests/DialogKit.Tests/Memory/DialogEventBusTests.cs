using System;
using System.Collections.Generic;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Memory;

public class DialogEventBusTests
{
    private static DialogEvent Event(string name) =>
        new(name, ParamBag.Empty, new DialogEventContext("s", "p", null, "g", null));

    [Fact]
    public void DeliversToExactNameSubscribersAndAllSubscribersInSubscriptionOrder()
    {
        var bus = new DialogEventBus();
        var order = new List<string>();
        bus.Subscribe("a", _ => order.Add("exact-1"));
        bus.Subscribe(null, _ => order.Add("all"));
        bus.Subscribe("a", _ => order.Add("exact-2"));
        bus.Subscribe("b", _ => order.Add("other"));

        bus.Publish(Event("a"));

        Assert.Equal(new[] { "exact-1", "all", "exact-2" }, order);
    }

    [Fact]
    public void PublishWithNoSubscribersDoesNothing()
    {
        Assert.Null(Record.Exception(() => new DialogEventBus().Publish(Event("a"))));
    }

    [Fact]
    public void DisposeUnsubscribes()
    {
        var bus = new DialogEventBus();
        var count = 0;
        var subscription = bus.Subscribe("a", _ => count++);
        bus.Publish(Event("a"));
        subscription.Dispose();
        bus.Publish(Event("a"));
        Assert.Equal(1, count);
    }

    [Fact]
    public void DisposeTwiceIsHarmless()
    {
        var bus = new DialogEventBus();
        var subscription = bus.Subscribe(null, _ => { });
        subscription.Dispose();
        Assert.Null(Record.Exception(() => subscription.Dispose()));
        Assert.Null(Record.Exception(() => bus.Publish(Event("a"))));
    }

    [Fact]
    public void UnsubscribingAnotherHandlerDuringPublishIsSafe()
    {
        var bus = new DialogEventBus();
        var called = new List<string>();
        IDisposable? second = null;
        bus.Subscribe(null, _ =>
        {
            called.Add("first");
            second?.Dispose();
        });
        second = bus.Subscribe(null, _ => called.Add("second"));

        bus.Publish(Event("a"));

        Assert.Equal(new[] { "first" }, called);
    }

    [Fact]
    public void SubscribingDuringPublishTakesEffectOnNextPublish()
    {
        var bus = new DialogEventBus();
        var late = 0;
        bus.Subscribe(null, _ => bus.Subscribe(null, __ => late++));

        bus.Publish(Event("a"));
        Assert.Equal(0, late);

        bus.Publish(Event("a"));
        Assert.Equal(1, late);
    }

    [Fact]
    public void ThrowingHandlerDoesNotStopOthersAndErrorsAreAggregated()
    {
        var bus = new DialogEventBus();
        var called = new List<string>();
        bus.Subscribe(null, _ => throw new InvalidOperationException("one"));
        bus.Subscribe(null, _ => called.Add("middle"));
        bus.Subscribe("a", _ => throw new ArgumentException("two"));
        bus.Subscribe(null, _ => called.Add("last"));

        var ex = Assert.Throws<AggregateException>(() => bus.Publish(Event("a")));

        Assert.Equal(new[] { "middle", "last" }, called);
        Assert.Equal(2, ex.InnerExceptions.Count);
        Assert.IsType<InvalidOperationException>(ex.InnerExceptions[0]);
        Assert.IsType<ArgumentException>(ex.InnerExceptions[1]);
    }

    [Fact]
    public void NoAggregateExceptionWhenHandlersSucceed()
    {
        var bus = new DialogEventBus();
        bus.Subscribe(null, _ => { });
        Assert.Null(Record.Exception(() => bus.Publish(Event("a"))));
    }

    [Fact]
    public void NullHandlerIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new DialogEventBus().Subscribe("a", null!));
    }
}
