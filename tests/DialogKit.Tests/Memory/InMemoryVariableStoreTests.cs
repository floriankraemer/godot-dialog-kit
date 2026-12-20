using System.Collections.Generic;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Memory;

public class InMemoryVariableStoreTests
{
    private static VariableKey Key(string name = "gold") => new(VariableScope.Player, "p1", name);

    [Fact]
    public void MissingVariableIsNull()
    {
        Assert.Null(new InMemoryVariableStore().Get(Key()));
    }

    [Fact]
    public void IntegersAreNormalizedToDouble()
    {
        var store = new InMemoryVariableStore();
        store.Set(Key(), 3);
        Assert.Equal(3.0, store.Get(Key()));
        Assert.IsType<double>(store.Get(Key()));
    }

    [Fact]
    public void BoolAndStringArePreserved()
    {
        var store = new InMemoryVariableStore();
        store.Set(Key("flag"), true);
        store.Set(Key("name"), "Ada");
        Assert.Equal(true, store.Get(Key("flag")));
        Assert.Equal("Ada", store.Get(Key("name")));
    }

    [Fact]
    public void ListsAreNormalizedToReadOnlyDoubles()
    {
        var store = new InMemoryVariableStore();
        store.Set(Key("list"), new List<int> { 1, 2 });
        var value = Assert.IsType<IReadOnlyList<object?>>(store.Get(Key("list")), exactMatch: false);
        Assert.Equal(new object?[] { 1.0, 2.0 }, value);
    }

    [Fact]
    public void SettingNullRemovesVariable()
    {
        var store = new InMemoryVariableStore();
        store.Set(Key(), 5);
        store.Set(Key(), null);
        Assert.Null(store.Get(Key()));
        Assert.False(store.Snapshot().ContainsKey(Key()));
    }

    [Fact]
    public void KeysDifferByScopeAndOwner()
    {
        var store = new InMemoryVariableStore();
        store.Set(new VariableKey(VariableScope.Global, "", "x"), 1);
        store.Set(new VariableKey(VariableScope.Player, "p1", "x"), 2);
        store.Set(new VariableKey(VariableScope.Player, "p2", "x"), 3);
        Assert.Equal(1.0, store.Get(new VariableKey(VariableScope.Global, "", "x")));
        Assert.Equal(2.0, store.Get(new VariableKey(VariableScope.Player, "p1", "x")));
        Assert.Equal(3.0, store.Get(new VariableKey(VariableScope.Player, "p2", "x")));
    }

    [Fact]
    public void SnapshotIsACopy()
    {
        var store = new InMemoryVariableStore();
        store.Set(Key(), 1);
        var snapshot = store.Snapshot();
        store.Set(Key(), 2);
        store.Set(Key("other"), 9);

        Assert.Equal(1.0, snapshot[Key()]);
        Assert.Single(snapshot);
    }
}
