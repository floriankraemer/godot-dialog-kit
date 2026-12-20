#if TOOLS
using System.Linq;
using DialogKit.Core;
using DialogKit.Editor;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotTests;

public class TestEditorPanel
{
    public void Run(T t)
    {
        OpenShowsNodesAndConnections(t);
        Gestures(t);
        MultiMoveAndDelete(t);
        AddNodes(t);
        SaveAndDirty(t);
        SwitchConfirmation(t);
        ReloadKeepsDirtyDocuments(t);
        ShortcutsAndUndo(t);
        ContentCrud(t);
        PluginSetting(t);
    }

    private static void OpenShowsNodesAndConnections(T t)
    {
        using var f = new PanelFixture();
        t.Check(f.Panel.OpenGraphId is null, "nothing open at start");
        t.Eq(string.Join(",", f.Panel.Browser.ItemsOf(ContentKind.Graph)), "broken,town", "browser lists dialogs");
        t.Eq(string.Join(",", f.Panel.Browser.ItemsOf(ContentKind.Faction)), "guild,rivals", "browser lists factions");
        f.Open();
        t.Eq(f.Panel.OpenGraphId, "town", "open graph id");
        t.Eq(string.Join(",", f.Panel.View.NodeIds), "greet,ask,reward,bye", "one GraphNode per node");
        var ask = f.Panel.View.GetGraphNode("ask")!;
        t.Check(ask.Title.Contains("ask") && ask.Title.Contains("choice"), "title has id and kind");
        t.Check(f.Panel.View.GetGraphNode("greet")!.Title.StartsWith('>'), "entry node is marked");
        t.Eq(ask.GetChildCount(), 3, "choice node: body + one slot per option");
        t.Check(ask.IsSlotEnabledLeft(0), "input slot");
        t.Check(ask.IsSlotEnabledRight(1) && ask.IsSlotEnabledRight(2), "output slots");
        t.Check(ask.GetChild<Label>(0).Text.Contains("2 option"), "body is the node summary");
        t.Eq(ask.GetChild<Label>(1).Text, "Quest", "port label");
        var drawn = f.Panel.View.DrawnConnections().Select(c => $"{c.From}:{c.Port}>{c.To}").OrderBy(s => s).ToList();
        t.Eq(string.Join(" ", drawn), "ask:option:o1>reward ask:option:o2>bye greet:next>ask reward:next>bye", "connections drawn");
        t.Check(!f.Panel.GetOpenEditor("town")!.IsDirty, "opening does not dirty");
    }

    private static void Gestures(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        var view = f.Panel.View;

        view.HandleConnectionRequest(f.NameOf("greet"), 0, f.NameOf("bye"), 0);
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Next, "bye", "connection_request connects");
        t.Check(view.DrawnConnections().Contains(("greet", "next", "bye")), "view redrawn after connect");
        t.Check(ed.IsDirty && f.Panel.TitleText.EndsWith('*'), "dirty marker in the title");
        f.Panel.Undo();
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Next, "ask", "undo restores connection");
        t.Check(view.DrawnConnections().Contains(("greet", "next", "ask")), "view redrawn after undo");

        view.HandleConnectionRequest(f.NameOf("ask"), 1, f.NameOf("reward"), 0);
        t.Eq(((ChoiceNode)ed.Graph.FindNode("ask")!).Options[1].Target, "reward", "option port connects second option");

        view.HandleDisconnectionRequest(f.NameOf("ask"), 0, f.NameOf("reward"), 0);
        t.Check(((ChoiceNode)ed.Graph.FindNode("ask")!).Options[0].Target is null, "disconnection_request clears the target");
        t.Check(!view.DrawnConnections().Contains(("ask", "option:o1", "reward")), "connection gone from view");

        var errors = 0;
        view.ErrorRaised += _ => errors++;
        view.HandleConnectionRequest(f.NameOf("bye"), 0, f.NameOf("greet"), 0);
        t.Eq(errors, 0, "end node has no output port: ignored without error");

        view.GetGraphNode("greet")!.PositionOffset = new Vector2(10, 20);
        view.HandleEndNodeMove();
        t.Eq(ed.Graph.Layout["greet"], new NodePosition(10, 20), "end_node_move stores the position");
        view.HandleEndNodeMove();
        var before = ed.CanUndo;
        f.Panel.Undo();
        t.Eq(ed.Graph.Layout["greet"], new NodePosition(0, 0), "undo restores the position");
        t.Check(before, "move was an undo step");
    }

    private static void MultiMoveAndDelete(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        var view = f.Panel.View;
        view.GetGraphNode("greet")!.PositionOffset = new Vector2(1, 1);
        view.GetGraphNode("ask")!.PositionOffset = new Vector2(2, 2);
        view.HandleEndNodeMove();
        t.Eq(ed.Graph.Layout["ask"], new NodePosition(2, 2), "both moved");
        f.Panel.Undo();
        t.Check(ed.Graph.Layout["greet"] == new NodePosition(0, 0) && ed.Graph.Layout["ask"] == new NodePosition(300, 0), "multi move is one undo step");

        view.HandleDeleteRequest(new[] { f.NameOf("reward") });
        t.Check(ed.Graph.FindNode("reward") is null, "delete removes the node");
        t.Check(((ChoiceNode)ed.Graph.FindNode("ask")!).Options[0].Target is null, "references to it are cleared");
        t.Check(!view.NodeIds.Contains("reward"), "view updated");
        f.Panel.Undo();
        t.Check(ed.Graph.FindNode("reward") is not null && ((ChoiceNode)ed.Graph.FindNode("ask")!).Options[0].Target == "reward", "undo restores node and references");

        view.HandleDeleteRequest(new[] { f.NameOf("reward"), f.NameOf("bye") });
        t.Eq(ed.Graph.Nodes.Count, 2, "multi delete");
        f.Panel.Undo();
        t.Eq(ed.Graph.Nodes.Count, 4, "multi delete is one undo step");

        var errors = 0;
        view.ErrorRaised += _ => errors++;
        view.HandleDeleteRequest(new[] { f.NameOf("greet") });
        t.Check(errors == 1 && ed.Graph.FindNode("greet") is not null, "entry node alone cannot be deleted: error shown, graph unchanged");
    }

    private static void AddNodes(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        var view = f.Panel.View;
        var id = view.AddNodeAt("line", null, new Vector2(40, 50));
        t.Eq(id, "line_1", "add node returns the id");
        t.Eq(ed.Graph.Layout["line_1"], new NodePosition(40, 50), "added at the position");
        t.Eq(ed.SelectedNodeId, "line_1", "new node is selected");
        t.Eq(f.Panel.Inspector.NodeId, "line_1", "inspector shows the new node");
        var menu = new PopupMenu();
        view.FillAddMenu(menu);
        t.Eq(menu.ItemCount, 7, "menu lists kinds except custom (no custom handlers registered)");
        menu.Free();
        t.Check(view.AddFromMenuValue("choice", new Vector2(1, 2)) is { } c && ed.Graph.FindNode(c) is ChoiceNode, "menu value adds a choice");
        var errors = 0;
        view.ErrorRaised += _ => errors++;
        t.Check(view.AddNodeAt("bogus") is null && errors == 1, "unknown kind is reported");
        f.Panel.Undo();
        f.Panel.Undo();
        t.Check(ed.Graph.FindNode("line_1") is null && ed.Graph.FindNode("choice_1") is null, "adds are undoable");
    }

    private static void SaveAndDirty(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        t.Check(f.Panel.SaveButton.Disabled, "save disabled while clean");
        f.Panel.View.HandleConnectionRequest(f.NameOf("greet"), 0, f.NameOf("bye"), 0);
        t.Check(!f.Panel.SaveButton.Disabled && !f.Panel.UndoButton.Disabled && f.Panel.RedoButton.Disabled, "toolbar state while dirty");
        f.Panel.Save();
        t.Check(!ed.IsDirty, "saved");
        t.Eq(f.Panel.TitleText, "town", "dirty marker removed");
        var back = f.Serializer.ReadGraph(f.Workspace.Read(ContentKind.Graph, "town")!);
        t.Eq(((LineNode)back.FindNode("greet")!).Next, "bye", "saved JSON reads back through the serializer");
        t.Eq(back.Nodes.Count, 4, "all nodes saved");
    }

    private static void SwitchConfirmation(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        f.Panel.RequestOpenGraph("broken");
        t.Eq(f.Panel.OpenGraphId, "broken", "clean switch needs no confirmation and happened");
        f.Panel.RequestOpenGraph("town");
        ed = f.Panel.CurrentEditor!;
        ed.SetEntry("ask");
        f.Panel.RequestOpenGraph("broken");
        t.Check(f.Panel.HasPendingSwitch && f.Panel.OpenGraphId == "town", "dirty switch waits for an answer");
        f.Panel.ResolvePendingSwitch(SwitchChoice.Cancel);
        t.Check(!f.Panel.HasPendingSwitch && f.Panel.OpenGraphId == "town" && ed.IsDirty, "cancel stays");
        f.Panel.RequestOpenGraph("broken");
        f.Panel.ResolvePendingSwitch(SwitchChoice.Discard);
        t.Eq(f.Panel.OpenGraphId, "broken", "discard switches");
        t.Check(f.Panel.GetOpenEditor("town") is null, "discarded document is dropped");
        t.Eq(f.Serializer.ReadGraph(f.Workspace.Read(ContentKind.Graph, "town")!).EntryNodeId, "greet", "discard did not write");
        f.Panel.RequestOpenGraph("town");
        f.Panel.CurrentEditor!.SetEntry("ask");
        f.Panel.RequestOpenGraph("broken");
        f.Panel.ResolvePendingSwitch(SwitchChoice.Save);
        t.Eq(f.Panel.OpenGraphId, "broken", "save switches");
        t.Eq(f.Serializer.ReadGraph(f.Workspace.Read(ContentKind.Graph, "town")!).EntryNodeId, "ask", "save wrote before switching");

        // Programmatic open keeps a dirty document in the background.
        f.Panel.CurrentEditor!.SetEntry("a");
        f.Panel.OpenGraph("town");
        t.Check(f.Panel.GetOpenEditor("broken") is { IsDirty: true }, "OpenGraph keeps unsaved documents");
    }

    private static void ReloadKeepsDirtyDocuments(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        var changed = f.Serializer.ReadGraph(f.Workspace.Read(ContentKind.Graph, "town")!) with { EntryNodeId = "ask" };
        f.Workspace.Write(ContentKind.Graph, "town", f.Serializer.Write(changed));
        t.Check(f.Panel.Reload("town"), "clean document is re-read");
        t.Eq(f.Panel.CurrentEditor!.Graph.EntryNodeId, "ask", "new content shown");
        ed = f.Panel.CurrentEditor!;
        ed.RenameNode("bye", "farewell");
        f.Workspace.Write(ContentKind.Graph, "town", f.Serializer.Write(changed with { EntryNodeId = "greet" }));
        t.Check(!f.Panel.Reload("town"), "dirty document is kept");
        t.Check(ReferenceEquals(f.Panel.CurrentEditor, ed) && ed.Graph.FindNode("farewell") is not null, "unsaved edits survive reload");
        t.Check(!f.Panel.Reload("broken"), "closed document is ignored");
    }

    private static void ShortcutsAndUndo(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        ed.SetEntry("ask");
        InputEventKey Key(Key code, bool shift = false) => new() { Keycode = code, Pressed = true, CtrlPressed = true, ShiftPressed = shift };
        t.Check(f.Panel.HandleShortcut(Key(Godot.Key.Z)) && ed.Graph.EntryNodeId == "greet", "Ctrl+Z undoes");
        t.Check(f.Panel.HandleShortcut(Key(Godot.Key.Z, true)) && ed.Graph.EntryNodeId == "ask", "Ctrl+Shift+Z redoes");
        t.Check(f.Panel.HandleShortcut(Key(Godot.Key.S)) && !ed.IsDirty, "Ctrl+S saves");
        t.Check(!f.Panel.HandleShortcut(new InputEventKey { Keycode = Godot.Key.S, Pressed = true }), "plain S is ignored");
        t.Check(!f.Panel.Redo() && f.Panel.Undo(), "Undo/Redo report availability");
        f.Panel.Visible = false;
        f.Panel._ShortcutInput(Key(Godot.Key.S));
        t.Check(ed.IsDirty, "hidden panel ignores shortcut input");
        f.Panel.Visible = true;
        f.Panel._ShortcutInput(Key(Godot.Key.S));
        t.Check(!ed.IsDirty, "visible panel saves through _ShortcutInput");
    }

    private static void ContentCrud(T t)
    {
        using var f = new PanelFixture();
        f.Panel.CreateContent(ContentKind.Graph, " New_Talk ");
        t.Eq(f.Panel.OpenGraphId, "new_talk", "created dialog is opened with a normalized id");
        t.Eq(f.Panel.CurrentEditor!.Graph.Nodes.Count, 1, "new dialog has an entry line");
        t.Check(f.Workspace.Read(ContentKind.Graph, "new_talk") is not null, "created dialog is saved");
        t.Check(Throws(() => f.Panel.CreateContent(ContentKind.Graph, "new_talk")), "duplicate refused");
        t.Check(Throws(() => f.Panel.CreateContent(ContentKind.Character, "../x")), "invalid id refused");
        f.Panel.CreateContent(ContentKind.Character, "smith");
        t.Check(f.Workspace.List(ContentKind.Character).Contains("smith"), "character created");
        t.Eq(f.Panel.ContentEditor.EditedId, "smith", "character shown in the Character tab");
        f.Panel.RenameContent(ContentKind.Graph, "new_talk", "talk2");
        t.Eq(f.Panel.OpenGraphId, "talk2", "renamed open dialog stays open");
        t.Check(f.Workspace.Read(ContentKind.Graph, "new_talk") is null && f.Serializer.ReadGraph(f.Workspace.Read(ContentKind.Graph, "talk2")!).Id == "talk2", "file renamed, id updated");
        f.Panel.DeleteContent(ContentKind.Graph, "talk2");
        t.Check(f.Panel.OpenGraphId is null && f.Workspace.Read(ContentKind.Graph, "talk2") is null, "deleted dialog is closed");
        f.Panel.DeleteContent(ContentKind.Character, "smith");
        t.Check(!f.Panel.Browser.ItemsOf(ContentKind.Character).Contains("smith"), "browser refreshed");
    }

    private static void PluginSetting(T t)
    {
        DialogKitPlugin.RegisterSettings();
        t.Check(ProjectSettings.HasSetting(DialogKitPlugin.ContentRootSetting), "content root setting registered");
        t.Eq(DialogKitPlugin.DefaultContentRoot, "res://dialog", "default content root (this repo's project.godot overrides it for the demo)");
    }

    private static bool Throws(System.Action a)
    {
        try { a(); return false; }
        catch (DialogException) { return true; }
    }
}
#endif
