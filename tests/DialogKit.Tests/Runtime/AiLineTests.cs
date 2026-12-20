using System;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class AiLineTests
{
    private static DialogGraph AiGraph() => Graph("main", "ai", "mira",
        new AiLineNode { Id = "ai", Instruction = "greet", Fallback = T("fallback text"), Next = "l" },
        Line("l", "after", null));

    [Fact]
    public async Task NoSynthesizer_UsesFallback()
    {
        using var f = new RuntimeFixture(graphs: AiGraph());
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fallback text", step.Text);
        Assert.False(step.IsAiGenerated);
    }

    [Fact]
    public async Task Success_UsesGeneratedTextAndAdvances()
    {
        var syn = new FakeSynthesizer();
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        var s = f.Session();
        var step = Assert.IsType<LineStep>(await s.StartAsync());
        Assert.Equal("generated", step.Text);
        Assert.True(step.IsAiGenerated);
        Assert.Equal("mira", step.SpeakerId);
        Assert.Contains("line.shown", f.Log.Names);
        Assert.Equal("generated", s.Transcript[0].Text);
        Assert.Equal("after", Assert.IsType<LineStep>(await s.AdvanceAsync()).Text);
    }

    [Fact]
    public async Task Exception_FallsBack()
    {
        var syn = new FakeSynthesizer { Behavior = (_, _) => throw new InvalidOperationException("boom") };
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fallback text", step.Text);
        Assert.False(step.IsAiGenerated);
    }

    [Fact]
    public async Task EmptyText_FallsBack()
    {
        var syn = new FakeSynthesizer { Behavior = (_, _) => Task.FromResult("  ") };
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        Assert.False(Assert.IsType<LineStep>(await f.Session().StartAsync()).IsAiGenerated);
    }

    [Fact]
    public async Task Timeout_FallsBack_EvenIfSynthesizerIgnoresToken()
    {
#pragma warning disable CA2016 // the test deliberately ignores the cancellation token: the timeout must still fall back
        var syn = new FakeSynthesizer { Behavior = async (_, _) => { await Task.Delay(TimeSpan.FromSeconds(30)); return "late"; } };
#pragma warning restore CA2016
        using var f = new RuntimeFixture(syn, aiTimeout: TimeSpan.FromMilliseconds(50), graphs: AiGraph());
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fallback text", step.Text);
        Assert.False(step.IsAiGenerated);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        var syn = new FakeSynthesizer { Behavior = async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return "x"; } };
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Session().StartAsync(ct: cts.Token));
    }
}

public class AiFallbackEventTests
{
    private static DialogGraph G() => Graph("main", "ai", "mira",
        new AiLineNode { Id = "ai", Instruction = "greet", Fallback = T("fb"), Next = null });

    [Fact]
    public async Task Failure_PublishesAiFallbackWithTypeNameOnly()
    {
        var syn = new FakeSynthesizer { Behavior = (_, _) => throw new InvalidOperationException("secret-key-123") };
        using var f = new RuntimeFixture(syn, graphs: G());
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fb", step.Text);
        var ev = Assert.Single(f.Log.Events, e => e.Name == DialogEventNames.AiFallback);
        Assert.Equal("ai", ev.Payload.GetString("node"));
        Assert.Equal("InvalidOperationException", ev.Payload.GetString("reason"));
    }

    [Fact]
    public async Task Timeout_UsesTimeoutReason()
    {
        var syn = new FakeSynthesizer { Behavior = async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return "x"; } };
        using var f = new RuntimeFixture(syn, aiTimeout: TimeSpan.FromMilliseconds(30), graphs: G());
        await f.Session().StartAsync();
        var ev = Assert.Single(f.Log.Events, e => e.Name == DialogEventNames.AiFallback);
        Assert.Equal("timeout", ev.Payload.GetString("reason"));
    }

    [Fact]
    public async Task Success_AndNoSynthesizer_PublishNoFallback()
    {
        using var f = new RuntimeFixture(new FakeSynthesizer(), graphs: G());
        await f.Session().StartAsync();
        using var g = new RuntimeFixture(graphs: G());
        await g.Session().StartAsync();
        Assert.DoesNotContain(DialogEventNames.AiFallback, f.Log.Names);
        Assert.DoesNotContain(DialogEventNames.AiFallback, g.Log.Names);
    }
}
