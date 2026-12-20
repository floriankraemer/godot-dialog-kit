#if TOOLS
using System;
using System.Linq;
using DialogKit.Core;
using DialogKit.Editor;
using DialogKit.Serialization;
using Godot;
using static DialogKit.GodotTests.PanelFixture;

namespace DialogKit.GodotTests;

public class TestNodeInspector
{
    public void Run(T t)
    {
        LineEditing(t);
        Renaming(t);
        ChoiceOptions(t);
        Conditions(t);
        EffectsAndEvents(t);
        OtherKinds(t);
        GraphAndCharacterTabs(t);
    }

    private static void Select(PanelFixture f, string id) => f.Panel.View.HandleNodeSelected(f.NameOf(id));

    private static void LineEditing(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        t.Eq(f.Panel.Inspector.NodeId, null, "nothing selected at first");
        Select(f, "greet");
        t.Eq(f.Panel.Inspector.NodeId, "greet", "selecting a node shows its form");
        t.Eq(ed.SelectedNodeId, "greet", "selection stored in the editor");
        Type(f.Find<TextEdit>("text_fallback"), "Hi there");
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Text.Fallback, "Hi there", "text edit updates the node");
        t.Check(f.Panel.View.GetGraphNode("greet")!.GetChild<Label>(0).Text.Contains("Hi there"), "node body redrawn");
        t.Eq(f.Find<TextEdit>("text_fallback").Text, "Hi there", "focused field is not rebuilt while typing");
        f.Panel.Undo();
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Text.Fallback, "Hello", "text edit is one undo step");
        t.Eq(f.Find<TextEdit>("text_fallback").Text, "Hello", "form follows undo");

        Press(f.Find<Button>("text_autokey"));
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Text.Key, "dlg.town.greet", "auto key uses the key scheme");
        Choose(f.Find<OptionButton>("speaker"), "player");
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Speaker, "player", "speaker picker");
        var speakers = f.Find<OptionButton>("speaker");
        t.Check(Enumerable.Range(0, speakers.ItemCount).Select(speakers.GetItemText).Intersect(new[] { "player", "narrator", "elder" }).Count() == 3, "speaker picker lists player, narrator and characters");
        Choose(f.Find<OptionButton>("next"), "bye");
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Next, "bye", "next picker connects");
        Type(f.Find<TextEdit>("comment"), "note");
        t.Eq(ed.Graph.FindNode("greet")!.Comment, "note", "comment");
    }

    private static void Renaming(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        Select(f, "ask");
        Type(f.Find<LineEdit>("id"), "menu");
        t.Check(ed.Graph.FindNode("menu") is not null && ed.Graph.FindNode("ask") is null, "id rename");
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Next, "menu", "references follow the rename");
        t.Eq(f.Panel.Inspector.NodeId, "menu", "inspector follows");
        t.Eq(ed.SelectedNodeId, "menu", "selection follows");
        t.Check(f.Panel.View.GetGraphNode("menu")!.Selected, "view keeps the node selected");
        Type(f.Find<LineEdit>("id"), "bye");
        t.Check(f.Panel.Inspector.ErrorText.Length > 0, "duplicate id shows an inline error");
        t.Check(ed.Graph.FindNode("menu") is not null, "model unchanged after a refused rename");
        t.Eq(ed.SelectedNodeId, "menu", "selection restored after a refused rename");
        Press(f.Find<Button>("set_entry"));
        t.Eq(ed.Graph.EntryNodeId, "menu", "set as entry");
    }

    private static void ChoiceOptions(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        Select(f, "ask");
        Press(f.Find<Button>("add_option"));
        var choice = () => (ChoiceNode)ed.Graph.FindNode("ask")!;
        t.Eq(choice().Options.Count, 3, "add option");
        var added = choice().Options[2].Id;
        t.Check(f.Panel.View.GetGraphNode("ask")!.GetChildCount() == 4, "new option port drawn");
        Press(f.Find<Button>($"opt_{added}_remove"));
        t.Eq(choice().Options.Count, 2, "remove option");
        Type(f.Find<TextEdit>("opt_o1_text_fallback"), "Quest!");
        t.Eq(choice().Options[0].Text.Fallback, "Quest!", "option text");
        Press(f.Find<Button>("opt_o1_text_autokey"));
        t.Eq(choice().Options[0].Text.Key, "dlg.town.ask.o1", "option auto key");
        Press(f.Find<Button>("opt_o1_down"));
        t.Eq(string.Join(",", choice().Options.Select(o => o.Id)), "o2,o1", "move option down");
        Press(f.Find<Button>("opt_o1_up"));
        t.Eq(string.Join(",", choice().Options.Select(o => o.Id)), "o1,o2", "move option up");
        f.Find<CheckBox>("opt_o1_once").ButtonPressed = true;
        t.Check(choice().Options[0].OnceOnly, "once only");
        var visibility = f.Find<OptionButton>("opt_o1_visibility");
        visibility.Select(1);
        visibility.EmitSignal(OptionButton.SignalName.ItemSelected, 1);
        t.Eq(choice().Options[0].Visibility, OptionVisibility.ShowDisabled, "visibility");
        Type(f.Find<TextEdit>("opt_o1_disabled_fallback"), "Not yet");
        t.Eq(choice().Options[0].DisabledReason?.Fallback, "Not yet", "disabled reason");
        Choose(f.Find<OptionButton>("opt_o1_target"), "bye");
        t.Eq(choice().Options[0].Target, "bye", "option target");
        Choose(f.Find<OptionButton>("opt_o1_target"), null);
        t.Check(choice().Options[0].Target is null, "option target cleared");
        Type(f.Find<TextEdit>("prompt_fallback"), "Well?");
        t.Eq(choice().Prompt?.Fallback, "Well?", "prompt");
    }

    private static void Conditions(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        Select(f, "ask");
        var option = () => ((ChoiceNode)ed.Graph.FindNode("ask")!).Options[0];
        var steps = 0;
        ed.Changed += _ => steps++;

        Type(f.Find<TextEdit>("opt_o1_condition_json"), "{ this is not json");
        t.Check(f.Find<Label>("opt_o1_condition_error").Visible && f.Find<Label>("opt_o1_condition_error").Text.Length > 0, "parse error shown inline");
        t.Check(option().Condition is null && steps == 0, "nothing changed on a parse error");
        Type(f.Find<TextEdit>("opt_o1_condition_json"), "{\"nope\": 1}");
        t.Check(f.Find<Label>("opt_o1_condition_error").Visible && steps == 0, "valid JSON that is not a condition shows an error");

        Type(f.Find<TextEdit>("opt_o1_condition_json"), "{\"type\":\"flag\",\"params\":{\"name\":\"met\"}}");
        t.Check(option().Condition is LeafCondition { Type: "flag" }, "valid JSON sets the condition");
        t.Check(!f.Find<Label>("opt_o1_condition_error").Visible, "error cleared");
        t.Check(f.Find<Label>("opt_o1_condition_summary").Text.Contains("flag(") && f.Find<Label>("opt_o1_condition_summary").Text.Contains("name=met"), "summary uses the formatter");
        t.Check(f.Panel.View.GetGraphNode("ask")!.GetChild<Label>(1).Text == "Quest", "port label unaffected");

        Press(f.Find<Button>("opt_o1_condition_clear"));
        t.Check(option().Condition is null, "clear condition");

        var simple = f.Find<OptionButton>("opt_o1_condition_type");
        t.Check(Enumerable.Range(0, simple.ItemCount).Select(simple.GetItemText).Contains("quest_state"), "simple form lists registered conditions");
        Choose(simple, "flag");
        Press(f.Find<Button>("opt_o1_condition_apply"));
        t.Check(option().Condition is null && f.Find<Label>("opt_o1_condition_error").Visible, "required field missing is reported");
        Type(f.FindIn<LineEdit>("opt_o1_condition_field", "field_name"), "met");
        Press(f.Find<Button>("opt_o1_condition_apply"));
        t.Check(option().Condition is LeafCondition { Type: "flag" } leaf && leaf.Params.GetString("name") == "met", "simple form builds a leaf");
        t.Check(f.Find<TextEdit>("opt_o1_condition_json").Text.Contains("\"flag\""), "JSON box follows");

        // branch routes
        var branch = f.Panel.View.AddNodeAt("branch")!;
        t.Eq(f.Panel.Inspector.NodeId, branch, "branch selected");
        Press(f.Find<Button>("add_route"));
        var b = () => (BranchNode)ed.Graph.FindNode(branch)!;
        t.Eq(b().Routes.Count, 1, "add route");
        Choose(f.Find<OptionButton>("route_0_target"), "bye");
        t.Eq(b().Routes[0].Target, "bye", "route target");
        Choose(f.Find<OptionButton>("default_target"), "greet");
        t.Eq(b().DefaultTarget, "greet", "default target");
        Type(f.Find<TextEdit>("route_0_condition_json"), "{\"type\":\"flag\",\"params\":{\"name\":\"x\"}}");
        t.Check(b().Routes[0].Condition is LeafCondition && b().Routes[0].Target == "bye", "route condition");
        Press(f.Find<Button>("route_0_remove"));
        t.Eq(b().Routes.Count, 0, "remove route");
    }

    private static void EffectsAndEvents(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        Select(f, "reward");
        var action = () => (ActionNode)ed.Graph.FindNode("reward")!;
        Choose(f.Find<OptionButton>("effects_type"), "emit_event");
        Press(f.Find<Button>("effects_add_button"));
        t.Check(action().Effects.Count == 0 && f.Find<Label>("effects_error").Visible, "missing required parameter is reported");
        Type(f.FindIn<LineEdit>("effects_field", "field_name"), "ping");
        Press(f.Find<Button>("effects_add_button"));
        t.Check(action().Effects.Count == 1 && action().Effects[0].Type == "emit_event" && action().Effects[0].Params.GetString("name") == "ping", "add effect from handler form");
        t.Check(f.Panel.View.GetGraphNode("reward")!.GetChild<Label>(0).Text.Contains("emit_event"), "node body shows the effect");
        Press(f.Find<Button>("effects_remove_0"));
        t.Eq(action().Effects.Count, 0, "remove effect");
        Type(f.Find<TextEdit>("effects_json"), "[{\"type\":\"set_var\",\"params\":{\"name\":\"v\",\"value\":1}}]");
        t.Check(action().Effects.Count == 1 && action().Effects[0].Type == "set_var", "effects JSON box");
        Type(f.Find<TextEdit>("effects_json"), "[{");
        t.Check(f.Find<Label>("effects_error").Visible && action().Effects.Count == 1, "bad effects JSON is shown, not thrown");

        Type(f.Find<LineEdit>("events_new_name"), "door.open");
        Type(f.Find<LineEdit>("events_new_payload"), "{\"id\": 3}");
        Press(f.Find<Button>("events_add_button"));
        t.Eq(string.Join(",", action().Events.Select(e => e.Name)), "quest.reward,door.open", "add event");
        t.Eq(action().Events[1].Payload.GetInt("id"), 3, "event payload");
        Press(f.Find<Button>("events_remove_0"));
        t.Eq(action().Events.Count, 1, "remove event");
        Type(f.Find<LineEdit>("events_new_payload"), "{bad");
        Type(f.Find<LineEdit>("events_new_name"), "x");
        Press(f.Find<Button>("events_add_button"));
        t.Check(f.Find<Label>("events_error").Visible && action().Events.Count == 1, "bad payload is shown, not thrown");
    }

    private static void OtherKinds(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        var view = f.Panel.View;

        var jump = view.AddNodeAt("jump")!;
        Choose(f.Find<OptionButton>("jump_graph"), "broken");
        t.Eq(((JumpNode)ed.Graph.FindNode(jump)!).GraphId, "broken", "jump graph");
        Choose(f.Find<OptionButton>("jump_node"), "a");
        t.Eq(((JumpNode)ed.Graph.FindNode(jump)!).NodeId, "a", "jump node picker lists the other graph's nodes");
        Choose(f.Find<OptionButton>("jump_graph"), null);
        Choose(f.Find<OptionButton>("jump_node"), "bye");
        t.Check(((JumpNode)ed.Graph.FindNode(jump)!) is { GraphId: null, NodeId: "bye" }, "jump within this graph");

        var ai = view.AddNodeAt("ai_line")!;
        Type(f.Find<TextEdit>("instruction"), "Greet them");
        Type(f.Find<TextEdit>("fallback_fallback"), "Hi");
        f.Find<SpinBox>("max_tokens").Value = 50;
        var node = (AiLineNode)ed.Graph.FindNode(ai)!;
        t.Check(node.Instruction == "Greet them" && node.Fallback.Fallback == "Hi" && node.MaxTokens == 50, "ai line fields");

        var end = view.AddNodeAt("end")!;
        Type(f.Find<LineEdit>("outcome"), "won");
        t.Eq(((EndNode)ed.Graph.FindNode(end)!).Outcome, "won", "end outcome");
        Type(f.Find<LineEdit>("outcome"), "");
        t.Check(((EndNode)ed.Graph.FindNode(end)!).Outcome is null, "empty outcome is null");

        var custom = view.AddNodeAt("custom", "zzz")!;
        t.Check(f.Panel.Inspector.GetChildren().OfType<Label>().Any(l => l.Text.Contains("zzz")), "unknown custom type shows a hint");
        t.Check(ed.Graph.FindNode(custom) is CustomNode { Type: "zzz" }, "custom node created");
    }

    private static void GraphAndCharacterTabs(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        Type(f.Find<TextEdit>("graph_variables"), "{ nope");
        t.Check(f.Panel.GraphSettings.ErrorText.Length > 0, "variables parse error shown");
        Type(f.Find<TextEdit>("graph_variables"), "{\"visits\": 2}");
        t.Eq(ed.Graph.LocalVariables.GetInt("visits"), 2, "local variables saved");
        Choose(f.Find<OptionButton>("graph_entry"), "ask");
        t.Eq(ed.Graph.EntryNodeId, "ask", "entry picker");
        Choose(f.Find<OptionButton>("graph_character"), null);
        t.Check(ed.Graph.CharacterId is null, "graph character cleared");

        // Opening a graph shows its character; edit and save through the workspace.
        f.Panel.OpenGraph("broken");
        f.Panel.OpenGraph("town");
        t.Eq(f.Panel.ContentEditor.EditedId, null, "no character for a graph without one");
        f.Panel.ContentEditor.ShowCharacter("elder");
        Type(f.Find<TextEdit>("char_name_fallback"), "Old Elder");
        Type(f.Find<LineEdit>("char_tags"), "wise, old");
        Choose(f.Find<OptionButton>("char_faction"), "rivals");
        Choose(f.Find<OptionButton>("char_default_dialog"), "town");
        Type(f.Find<TextEdit>("persona_Description"), "A wise elder");
        Type(f.Find<TextEdit>("persona_ExampleLines"), "Hm.\nWell.");
        Press(f.Find<Button>("save_content"));
        var c = f.Serializer.ReadCharacter(f.Workspace.Read(ContentKind.Character, "elder")!);
        t.Check(c.Name.Fallback == "Old Elder" && c.FactionId == "rivals" && c.DefaultDialogId == "town", "character saved");
        t.Check(string.Join("|", c.Tags) == "wise|old" && c.Persona.Description == "A wise elder" && c.Persona.ExampleLines.Count == 2, "tags and persona saved");

        f.Panel.ContentEditor.ShowFaction("guild");
        Press(f.Find<Button>("relation_add"));
        f.Find<SpinBox>("relation_weight_0").Value = -0.5;
        Type(f.Find<TextEdit>("fac_name_fallback"), "The Guild");
        Press(f.Find<Button>("save_content"));
        var fac = f.Serializer.ReadFaction(f.Workspace.Read(ContentKind.Faction, "guild")!);
        t.Check(fac.Relations.ContainsKey("rivals") && Math.Abs(fac.Relations["rivals"] - -0.5) < 1e-9 && fac.Name.Fallback == "The Guild", "faction relations saved");
        Press(f.Find<Button>("relation_remove_0"));
        Press(f.Find<Button>("save_content"));
        t.Eq(f.Serializer.ReadFaction(f.Workspace.Read(ContentKind.Faction, "guild")!).Relations.Count, 0, "relation removed");
    }
}
#endif
