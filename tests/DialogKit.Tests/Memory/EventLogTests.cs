using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Memory;

public class EventLogTests
{
    private static DialogEvent Event(string name) =>
        new(name, ParamBag.Empty, new DialogEventContext("s", "p", null, "g", null));

    [Fact]
    public void RecordsAllEventsInOrder()
    {
        var bus = new DialogEventBus();
        using var log = new EventLog(bus);

        bus.Publish(Event("dialog.started"));
        bus.Publish(Event("line.shown"));

        Assert.Equal(new[] { "dialog.started", "line.shown" }, log.Names);
        Assert.Equal(2, log.Events.Count);
        Assert.Same(log.Events[0].Context, Assert.Single(log.Events, e => e.Name == "dialog.started").Context);
    }

    [Fact]
    public void DisposeStopsRecording()
    {
        var bus = new DialogEventBus();
        var log = new EventLog(bus);
        bus.Publish(Event("a"));
        log.Dispose();
        bus.Publish(Event("b"));

        Assert.Equal(new[] { "a" }, log.Names);
    }

    [Fact]
    public void DisposeTwiceIsHarmless()
    {
        var log = new EventLog(new DialogEventBus());
        log.Dispose();
        Assert.Null(Record.Exception(() => log.Dispose()));
    }
}
