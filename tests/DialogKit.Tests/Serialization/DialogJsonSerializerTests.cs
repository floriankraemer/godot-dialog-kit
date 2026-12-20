using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Serialization;

public class DialogJsonSerializerTests
{
    private readonly DialogJsonSerializer _s = new();

    [Fact]
    public void Graph_round_trip_is_lossless()
    {
        var json = _s.Write(Samples.FullGraph());
        var read = _s.ReadGraph(json);
        Assert.Equal(json, _s.Write(read));
    }

    [Fact]
    public void Graph_read_restores_every_field()
    {
        var g = _s.ReadGraph(_s.Write(Samples.FullGraph()));
        Assert.Equal("merchant_intro", g.Id);
        Assert.Equal("merchant", g.CharacterId);
        Assert.Equal("greet", g.EntryNodeId);
        Assert.Equal(8, g.Nodes.Count);
        Assert.False(g.LocalVariables.GetBool("met", true));
        Assert.Equal(2, g.LocalVariables.GetInt("visits"));
        Assert.Equal(3, g.LocalVariables.GetList("tags").Count);
        Assert.Equal(new NodePosition(10, 20.5f), g.Layout["greet"]);

        var line = Assert.IsType<LineNode>(g.FindNode("greet"));
        Assert.Equal("merchant", line.Speaker);
        Assert.Equal(new LocalizedText("merchant.greet", "Welcome!"), line.Text);
        Assert.Equal("ask", line.Next);
        Assert.Equal("opening", line.Comment);

        var choice = Assert.IsType<ChoiceNode>(g.FindNode("ask"));
        Assert.Equal("merchant.prompt", choice.Prompt!.Key);
        var buy = choice.Options[0];
        Assert.Equal(OptionVisibility.ShowDisabled, buy.Visibility);
        Assert.True(buy.OnceOnly);
        Assert.Equal("Not yet.", buy.DisabledReason!.Fallback);
        Assert.Equal("route", buy.Target);
        Assert.Equal("set_flag", buy.Effects[0].Type);
        Assert.Equal("shop.open", buy.Events[0].Name);
        Assert.Equal("main", buy.Events[0].Payload.GetString("shop"));
        var all = Assert.IsType<AllCondition>(buy.Condition);
        Assert.IsType<LeafCondition>(all.Items[0]);
        var any = Assert.IsType<AnyCondition>(all.Items[1]);
        Assert.IsType<NotCondition>(any.Items[0]);
        Assert.Null(choice.Options[1].Target);
        Assert.Null(choice.Options[1].Condition);

        var branch = Assert.IsType<BranchNode>(g.FindNode("route"));
        Assert.Equal("act", branch.Routes[0].Target);
        Assert.Equal("ai", branch.DefaultTarget);

        var act = Assert.IsType<ActionNode>(g.FindNode("act"));
        Assert.Single(act.Effects);
        Assert.Equal("quest.reward", act.Events[0].Name);

        var jmp = Assert.IsType<JumpNode>(g.FindNode("jmp"));
        Assert.Equal(("other", "start"), (jmp.GraphId, jmp.NodeId));

        var ai = Assert.IsType<AiLineNode>(g.FindNode("ai"));
        Assert.Equal((120, "Greet", "player"), (ai.MaxTokens, ai.Instruction, ai.Speaker));
        Assert.Equal("merchant.ai", ai.Fallback.Key);

        var cust = Assert.IsType<CustomNode>(g.FindNode("cust"));
        Assert.Equal("shop_ui", cust.Type);
        Assert.Equal("main", cust.Params.GetString("shop"));

        var end = Assert.IsType<EndNode>(g.FindNode("fin"));
        Assert.Equal("done", end.Outcome);
        Assert.Equal(3, end.Events[0].Payload.GetInt("n"));
    }

    [Fact]
    public void Written_json_uses_snake_case_format_first_and_custom_handler_key()
    {
        var obj = JsonNode.Parse(_s.Write(Samples.FullGraph()))!.AsObject();
        Assert.Equal("format", obj.First().Key);
        Assert.Equal(1, (int)obj["format"]!);
        var nodes = obj["nodes"]!.AsArray();
        Assert.Equal("shop_ui", (string)nodes[6]!["handler"]!);
        Assert.Equal("custom", (string)nodes[6]!["type"]!);
        Assert.Equal(120, (int)nodes[5]!["max_tokens"]!);
        var opt = nodes[1]!["options"]![0]!;
        Assert.Equal("show_disabled", (string)opt["visibility"]!);
        Assert.NotNull(opt["disabled_reason"]);
        Assert.NotNull(opt["if"]!["all"]);
        Assert.Equal("act", (string)nodes[2]!["routes"]![0]!["to"]!);
        Assert.NotNull(nodes[2]!["routes"]![0]!["if"]);
        Assert.Equal("ai", (string)nodes[2]!["default"]!);
        Assert.Equal("other", (string)nodes[4]!["graph"]!);
        Assert.Equal(10, (int)obj["layout"]!["greet"]![0]!);
    }

    [Fact]
    public void Written_json_omits_empty_and_default_fields()
    {
        var g = new DialogGraph
        {
            Id = "g", EntryNodeId = "a",
            Nodes = new DialogNode[]
            {
                new LineNode { Id = "a", Text = new LocalizedText("", "hi") },
                new AiLineNode { Id = "b", Instruction = "x" },
                new ChoiceNode { Id = "c", Options = new[] { new DialogOption { Id = "o", Text = new LocalizedText("", "t") } } },
            },
        };
        var obj = JsonNode.Parse(_s.Write(g))!.AsObject();
        Assert.False(obj.ContainsKey("character"));
        Assert.False(obj.ContainsKey("variables"));
        Assert.False(obj.ContainsKey("layout"));
        var nodes = obj["nodes"]!.AsArray();
        Assert.False(nodes[0]!.AsObject().ContainsKey("next"));
        Assert.False(nodes[0]!.AsObject().ContainsKey("speaker"));
        Assert.False(nodes[0]!.AsObject().ContainsKey("comment"));
        Assert.False(nodes[1]!.AsObject().ContainsKey("max_tokens"));
        Assert.False(nodes[1]!.AsObject().ContainsKey("fallback"));
        var opt = nodes[2]!["options"]![0]!.AsObject();
        Assert.Equal(new[] { "id", "text" }, opt.Select(kv => kv.Key).ToArray());
    }

    [Fact]
    public void Output_is_indented()
    {
        Assert.Contains("\n  \"format\": 1", _s.Write(Samples.FullGraph()));
    }

    [Fact]
    public void Localized_text_accepts_plain_string()
    {
        var g = _s.ReadGraph("""
            {"format":1,"id":"g","entry":"a","nodes":[{"id":"a","type":"line","text":"Hello there"}]}
            """);
        Assert.Equal(new LocalizedText("", "Hello there"), ((LineNode)g.Nodes[0]).Text);
    }

    [Fact]
    public void Localized_text_is_written_as_object()
    {
        var node = JsonNode.Parse(_s.Write(Samples.FullGraph()))!["nodes"]![0]!["text"]!;
        Assert.Equal("merchant.greet", (string)node["key"]!);
        Assert.Equal("Welcome!", (string)node["text"]!);
    }

    [Fact]
    public void Character_round_trip_is_lossless()
    {
        var json = _s.Write(Samples.FullCharacter());
        var c = _s.ReadCharacter(json);
        Assert.Equal(json, _s.Write(c));
        Assert.Equal("guild", c.FactionId);
        Assert.Equal(new[] { "trader", "human" }, c.Tags);
        Assert.Equal("merchant_intro", c.DefaultDialogId);
        Assert.Equal("Smuggler.", c.Persona.Secrets);
        Assert.Equal("No politics.", c.Persona.Boundaries);
        Assert.Equal(2, c.Persona.ExampleLines.Count);
        Assert.Equal(3, c.Attributes.GetInt("voice"));
        Assert.Equal("Mira", c.Name.Fallback);
    }

    [Fact]
    public void Character_minimal_omits_optional_fields()
    {
        var obj = JsonNode.Parse(_s.Write(new CharacterDef { Id = "x", Name = new LocalizedText("", "X") }))!.AsObject();
        Assert.Equal(new[] { "format", "id", "name" }, obj.Select(kv => kv.Key).ToArray());
        var c = _s.ReadCharacter("""{"format":1,"id":"x","name":"X"}""");
        Assert.Null(c.FactionId);
        Assert.True(c.Persona.IsEmpty);
    }

    [Fact]
    public void Faction_round_trip_is_lossless()
    {
        var json = _s.Write(Samples.FullFaction());
        var f = _s.ReadFaction(json);
        Assert.Equal(json, _s.Write(f));
        Assert.Equal(-0.5, f.Relations["thieves"]);
        Assert.Equal("gold", f.Attributes.GetString("color"));
    }

    [Fact]
    public void Param_bag_numbers_become_double_and_nested_structures_survive()
    {
        var g = _s.ReadGraph("""
            {"format":1,"id":"g","entry":"a","variables":{"n":3,"o":{"k":[1,"two",null,true]}},
             "nodes":[{"id":"a","type":"end"}]}
            """);
        Assert.IsType<double>(g.LocalVariables["n"]);
        var o = Assert.IsType<ParamBag>(g.LocalVariables["o"]);
        var list = o.GetList("k");
        Assert.Equal(new object?[] { 1.0, "two", null, true }, list);
    }

    [Theory]
    [InlineData("""{"format":2,"id":"g","entry":"a","nodes":[]}""", "format")]
    [InlineData("""{"format":1,"entry":"a","nodes":[]}""", "id")]
    [InlineData("""{"format":1,"id":"g","nodes":[]}""", "entry")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"a","type":"bogus"}]}""", "nodes[0].type")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"type":"end"}]}""", "nodes[0].id")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"a","type":"custom"}]}""", "nodes[0].handler")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"a","type":"end"},{"id":"b","type":"choice","options":[{"id":"x"},{"id":"y","if":{"bogus":1}}]}]}""", "nodes[1].options[1].if")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"b","type":"choice","options":[{"id":"x","visibility":"nope"}]}]}""", "nodes[0].options[0].visibility")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"b","type":"branch","routes":[{"to":"a"}]}]}""", "nodes[0].routes[0].if")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"b","type":"action","effects":[{"params":{}}]}]}""", "nodes[0].effects[0].type")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"b","type":"end","events":[{"payload":{}}]}]}""", "nodes[0].events[0].name")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[{"id":"b","type":"line","text":5}]}""", "nodes[0].text")]
    [InlineData("""{"format":1,"id":"g","entry":"a","nodes":[],"layout":{"a":[1]}}""", "layout.a")]
    public void Invalid_graph_reports_json_path(string json, string path)
    {
        var ex = Assert.Throws<DialogFormatException>(() => _s.ReadGraph(json));
        Assert.Equal(path, ex.Path);
        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void Malformed_json_throws_format_exception()
    {
        Assert.Throws<DialogFormatException>(() => _s.ReadGraph("{ nope"));
        Assert.Throws<DialogFormatException>(() => _s.ReadGraph("[]"));
    }

    [Fact]
    public void Format_exception_is_a_dialog_exception()
    {
        Assert.IsType<DialogException>(new DialogFormatException("p", "m"), exactMatch: false);
    }

    [Fact]
    public void Character_and_faction_errors_have_paths()
    {
        Assert.Equal("id", Assert.Throws<DialogFormatException>(() => _s.ReadCharacter("""{"format":1}""")).Path);
        Assert.Equal("format", Assert.Throws<DialogFormatException>(() => _s.ReadFaction("""{"format":9,"id":"f"}""")).Path);
        Assert.Equal("relations.x", Assert.Throws<DialogFormatException>(() => _s.ReadFaction("""{"format":1,"id":"f","relations":{"x":"a"}}""")).Path);
        Assert.Equal("persona.example_lines[0]", Assert.Throws<DialogFormatException>(() => _s.ReadCharacter("""{"format":1,"id":"f","persona":{"example_lines":[1]}}""")).Path);
    }
}
