using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class AiToolsTests
{
    private const string NoProvider = "No AI provider configured (set DIALOGKIT_AI_PROVIDER)";

    [Fact]
    public void PersonaPromptDescribesTheCharacter()
    {
        var data = McpKit.Ok(McpKit.Host(), "dialog_build_persona_prompt", "{\"character\":\"npc\"}");
        var prompt = (string)data["prompt"]!;
        Assert.Contains("You are Npc.", prompt);
        Assert.Contains("A gruff guard.", prompt);
        Assert.Contains("Faction: Town", prompt);
        Assert.Contains("English", prompt);
    }

    [Fact]
    public void PersonaPromptUsesSimulationStandingQuestsAndLocale()
    {
        var host = McpKit.Host();
        McpKit.Ok(host, "dialog_sim_set_context", "{\"standing\":{\"npc\":60},\"quests\":{\"q1\":\"active\"}}");
        var prompt = (string)McpKit.Ok(host, "dialog_build_persona_prompt", "{\"character\":\"npc\",\"graph\":\"g1\",\"locale\":\"de\"}")["prompt"]!;
        Assert.Contains("Honored", prompt);
        Assert.Contains("q1: Active", prompt);
        Assert.Contains("German", prompt);
    }

    [Fact]
    public void PersonaPromptErrors()
    {
        var host = McpKit.Host();
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_build_persona_prompt", "{\"character\":\"ghost\"}"));
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_build_persona_prompt", "{\"character\":\"npc\",\"graph\":\"ghost\"}"));
    }

    [Fact]
    public void GenerateLineNeedsAProvider()
    {
        Assert.Equal(NoProvider, McpKit.Fail(McpKit.Host(), "dialog_ai_generate_line", "{\"character\":\"npc\",\"instruction\":\"Greet\"}"));
    }

    [Fact]
    public void GenerateLineSendsPersonaAndInstructionAndCleansTheReply()
    {
        var ai = new MockAiProvider(_ => "\"Move along, citizen.\"\n\nExtra paragraph.");
        var data = McpKit.Ok(McpKit.Host(ai: ai), "dialog_ai_generate_line", "{\"character\":\"npc\",\"instruction\":\"Tell them to leave\"}");
        Assert.Equal("Move along, citizen.", (string)data["text"]!);
        var request = Assert.Single(ai.Requests);
        Assert.Contains("A gruff guard.", request.SystemPrompt);
        Assert.Contains("Tell them to leave", request.Messages[^1].Content);
        Assert.Null(data["applied"]);
    }

    [Fact]
    public void GenerateLineAppliesToALineNodeThroughTheGraphEditPath()
    {
        var ws = McpKit.Workspace();
        var host = McpKit.Host(ws, ai: new MockAiProvider("Halt!"));
        var data = McpKit.Ok(host, "dialog_ai_generate_line",
            "{\"character\":\"npc\",\"instruction\":\"Stop them\",\"apply_to\":{\"graph\":\"g1\",\"node\":\"greet\"}}");
        Assert.Equal("greet", (string)data["applied"]!["node"]!);
        Assert.Equal("Halt!", ((LineNode)McpKit.ReadGraph(ws, "g1").FindNode("greet")!).Text.Fallback);
    }

    [Fact]
    public void GenerateLineAppliesToAnAiLineFallbackViaTheLiveEditor()
    {
        var ws = McpKit.Workspace();
        var editor = new FakeEditorSurface();
        var live = new DialogKit.Authoring.GraphEditor(McpKit.ReadGraph(ws, "g1"));
        live.AddNode("ai_line", "ai1");
        editor.Open_["g1"] = live;
        McpKit.Ok(McpKit.Host(ws, editor, new MockAiProvider("Welcome.")), "dialog_ai_generate_line",
            "{\"character\":\"npc\",\"instruction\":\"Greet\",\"apply_to\":{\"graph\":\"g1\",\"node\":\"ai1\"}}");
        Assert.Equal("Welcome.", ((AiLineNode)live.Graph.FindNode("ai1")!).Fallback.Fallback);
        Assert.Contains("g1", editor.Saved);
    }

    [Fact]
    public void GenerateLineApplyErrorsDoNotLoseTheProviderCall()
    {
        var host = McpKit.Host(ai: new MockAiProvider("Hi."));
        Assert.Contains("choice", McpKit.Fail(host, "dialog_ai_generate_line",
            "{\"character\":\"npc\",\"instruction\":\"x\",\"apply_to\":{\"graph\":\"g1\",\"node\":\"ask\"}}"));
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_ai_generate_line",
            "{\"character\":\"npc\",\"instruction\":\"x\",\"apply_to\":{\"graph\":\"g1\",\"node\":\"ghost\"}}"));
    }

    [Fact]
    public void ProviderFailuresBecomeErrors()
    {
        var host = McpKit.Host(ai: new MockAiProvider(_ => throw new DialogAiException("rate limited", 429)));
        Assert.Contains("rate limited", McpKit.Fail(host, "dialog_ai_generate_line", "{\"character\":\"npc\",\"instruction\":\"x\"}"));
        var empty = McpKit.Host(ai: new MockAiProvider(_ => "  "));
        Assert.Contains("empty", McpKit.Fail(empty, "dialog_ai_generate_line", "{\"character\":\"npc\",\"instruction\":\"x\"}"));
    }

    [Fact]
    public void NodeRemovedDuringTheAiCallGivesAClearError()
    {
        var ws = McpKit.Workspace();
        var provider = new MockAiProvider(_ =>
        {
            var g = McpKit.ReadGraph(ws, "g1");
            ws.Write(ContentKind.Graph, "g1", McpKit.Serializer.Write(g with { Nodes = g.Nodes.Where(n => n.Id != "greet").ToArray() }));
            return "Halt!";
        });
        var msg = McpKit.Fail(McpKit.Host(ws, ai: provider), "dialog_ai_generate_line",
            "{\"character\":\"npc\",\"instruction\":\"Stop\",\"apply_to\":{\"graph\":\"g1\",\"node\":\"greet\"}}");
        Assert.Contains("Node 'greet' no longer exists", msg);
    }

    [Fact]
    public void InstructionTextIsSharedWithTheSynthesizer()
    {
        Assert.Equal("Say your next line.", AiLineSynthesizer.BuildInstruction("  "));
        Assert.Equal("Say your next line. Goal: Greet", AiLineSynthesizer.BuildInstruction(" Greet "));
    }
}
