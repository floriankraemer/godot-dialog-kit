#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// Draws a <see cref="GraphEditor"/>'s graph as a <see cref="GraphEdit"/>: one <see cref="GraphNode"/> per dialog node with one
/// input slot and one output slot per <see cref="GraphPorts"/> port. User gestures are translated into editor operations;
/// the view is rebuilt from the model after every change.
/// </summary>
[Tool]
public partial class DialogGraphView : GraphEdit
{
    private static readonly Dictionary<string, Color> KindColors = new()
    {
        [NodeKinds.Line] = new Color(0.25f, 0.42f, 0.65f),
        [NodeKinds.Choice] = new Color(0.65f, 0.45f, 0.2f),
        [NodeKinds.Branch] = new Color(0.5f, 0.35f, 0.65f),
        [NodeKinds.Action] = new Color(0.3f, 0.55f, 0.35f),
        [NodeKinds.Jump] = new Color(0.55f, 0.55f, 0.25f),
        [NodeKinds.AiLine] = new Color(0.2f, 0.55f, 0.6f),
        [NodeKinds.End] = new Color(0.6f, 0.3f, 0.3f),
        [NodeKinds.Custom] = new Color(0.45f, 0.45f, 0.5f),
    };

    private readonly Dictionary<string, string> _nameById = new();
    private readonly Dictionary<string, string> _idByName = new();
    private readonly PopupMenu _menu = new() { Name = "AddNodeMenu" };
    private GraphEditor? _editor;
    private IHandlerRegistry? _registry;
    private string? _highlight;
    private bool _rebuilding;
    private int _fitToken;
    private readonly Dictionary<string, Vector2> _arranged = new();
    private Vector2 _menuGraphPosition;

    /// <summary>Raised when the user selects a node (or the view selects one through <see cref="SelectNode"/>); null when nothing is selected.</summary>
    public event Action<string?>? NodeSelectedById;

    /// <summary>Raised when a gesture was rejected by the model (for a status line).</summary>
    public event Action<string>? ErrorRaised;

    public DialogGraphView()
    {
        Name = "GraphView";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        RightDisconnects = true;
        AddChild(_menu);
        _menu.IdPressed += OnMenuId;
        ConnectionRequest += (from, fromPort, to, toPort) => HandleConnectionRequest(from, (int)fromPort, to, (int)toPort);
        DisconnectionRequest += (from, fromPort, to, toPort) => HandleDisconnectionRequest(from, (int)fromPort, to, (int)toPort);
        DeleteNodesRequest += names => HandleDeleteRequest(names.Select(n => n.ToString()));
        EndNodeMove += HandleEndNodeMove;
        NodeSelected += node => HandleNodeSelected(node.Name);
        NodeDeselected += _ => { };
        PopupRequest += position =>
        {
            _menuGraphPosition = (position + ScrollOffset) / Zoom;
            FillAddMenu(_menu);
            _menu.Position = (Vector2I)(GetScreenPosition() + position);
            _menu.Popup();
        };
    }

    /// <summary>Binds the view to a document (null clears it) and draws it.</summary>
    public void Bind(GraphEditor? editor, IHandlerRegistry? registry)
    {
        var changed = !ReferenceEquals(_editor, editor);
        if (changed) _arranged.Clear();
        _editor = editor;
        _registry = registry;
        Rebuild();
        if (changed && editor is not null && IsInsideTree()) FitToViewWhenReady();
    }

    /// <summary>Ids of the drawn nodes, in graph order.</summary>
    public IReadOnlyList<string> NodeIds => _editor?.Graph.Nodes.Select(n => n.Id).Where(_nameById.ContainsKey).ToList() ?? new List<string>();

    /// <summary>The drawn node for a dialog node id, or null.</summary>
    public GraphNode? GetGraphNode(string nodeId) =>
        _nameById.TryGetValue(nodeId, out var name) ? GetNodeOrNull<GraphNode>(name) : null;

    /// <summary>The connections currently drawn, as dialog node ids and port ids.</summary>
    public IReadOnlyList<(string From, string Port, string To)> DrawnConnections()
    {
        var result = new List<(string, string, string)>();
        if (_editor is null) return result;
        foreach (var c in GetConnectionList())
        {
            var from = _idByName[c["from_node"].AsString()];
            var to = _idByName[c["to_node"].AsString()];
            var ports = GraphPorts.OutputsOf(_editor.Graph.FindNode(from)!, _editor.Graph.Id);
            result.Add((from, ports[c["from_port"].AsInt32()].PortId, to));
        }
        return result;
    }

    /// <summary>Redraws all nodes and connections from the model. Scroll and zoom are kept.</summary>
    public void Rebuild()
    {
        _rebuilding = true;
        try
        {
            ClearConnections();
            foreach (var child in GetChildren().OfType<GraphElement>().ToList())
            {
                RemoveChild(child);
                child.QueueFree();
            }
            _nameById.Clear();
            _idByName.Clear();
            if (_editor is null) return;
            var graph = _editor.Graph;
            var index = 0;
            foreach (var node in graph.Nodes)
            {
                var name = "n" + index;
                _nameById[node.Id] = name;
                _idByName[name] = node.Id;
                AddChild(BuildNode(graph, node, name, index));
                index++;
            }
            foreach (var (from, port, to) in GraphPorts.Connections(graph))
            {
                var ports = GraphPorts.OutputsOf(graph.FindNode(from)!, graph.Id);
                ConnectNode(_nameById[from], ports.ToList().FindIndex(p => p.PortId == port), _nameById[to], 0);
            }
            if (_editor.SelectedNodeId is { } selected && GetGraphNode(selected) is { } gn) gn.Selected = true;
        }
        finally
        {
            _rebuilding = false;
        }
    }

    /// <summary>Selects a node in the view and the model (does not raise <see cref="NodeSelectedById"/> twice).</summary>
    public void SelectNode(string nodeId)
    {
        if (GetGraphNode(nodeId) is not { } target) return;
        foreach (var other in GetChildren().OfType<GraphNode>()) other.Selected = other == target;
        if (_editor is not null) _editor.SelectedNodeId = nodeId;
    }


    /// <summary>
    /// Zooms and scrolls so that all nodes are visible (never zooms in beyond 100%). Asks again on the next frames while the view
    /// or its nodes have no size yet, so it can be called right after opening a dialog.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S3168:\"async\" methods should not return \"void\"", Justification = "Public fire-and-forget API (cannot change the signature); body awaits Godot frame signals and has no exception-bearing work to observe.")]
    public async void FitToViewWhenReady()
    {
        var token = ++_fitToken;
        for (var i = 0; i < 10; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (token != _fitToken || !IsInsideTree()) return;
            if (i >= 1 && FitToView()) return;
        }
    }

    /// <summary>Column width and row height (graph units) that keep the drawn nodes apart, from their actual sizes.</summary>
    public (float Column, float Row) Spacing()
    {
        var nodes = GetChildren().OfType<GraphNode>().ToList();
        if (nodes.Count == 0 || nodes.Any(n => n.Size.X < 1)) return (300, 180);
        return (Mathf.Max(300, nodes.Max(n => n.Size.X) + 60), Mathf.Max(180, nodes.Max(n => n.Size.Y) + 40));
    }

    /// <summary>
    /// Nodes without a stored position are laid out in rows of five, each row as tall as its tallest node, so tall nodes
    /// (a choice with many options) never overlap the row below. Only the view is changed, nothing is stored in the dialog.
    /// </summary>
    private void ArrangeUnplaced(List<GraphNode> nodes)
    {
        if (_editor is null) return;
        var unplaced = nodes.Where(n => !_editor.Graph.Layout.ContainsKey(_idByName[n.Name])).ToList();
        if (unplaced.Count == 0) return;
        var column = Mathf.Max(300, unplaced.Max(n => n.Size.X) + 60);
        float y = 0;
        for (var start = 0; start < unplaced.Count; start += 5)
        {
            var row = unplaced.Skip(start).Take(5).ToList();
            for (var i = 0; i < row.Count; i++)
            {
                row[i].PositionOffset = new Vector2(i * column, y);
                _arranged[_idByName[row[i].Name]] = row[i].PositionOffset;
            }
            y += row.Max(n => n.Size.Y) + 40;
        }
    }

    /// <summary>Zooms and scrolls so that all nodes are visible. Returns false when the view or the nodes have no size yet.</summary>
    public bool FitToView(float padding = 24)
    {
        var nodes = GetChildren().OfType<GraphNode>().ToList();
        if (nodes.Count == 0) return true;
        if (Size.X < 10 || Size.Y < 10 || nodes.Any(n => n.Size.X < 1)) return false;
        ArrangeUnplaced(nodes);
        var pad = EditorUi.Px(padding);
        var top = EditorUi.Px(44); // room for the GraphEdit's own zoom toolbar in the top left corner
        var min = new Vector2(nodes.Min(n => n.PositionOffset.X), nodes.Min(n => n.PositionOffset.Y));
        var max = new Vector2(nodes.Max(n => n.PositionOffset.X + n.Size.X), nodes.Max(n => n.PositionOffset.Y + n.Size.Y));
        var bounds = max - min;
        var zoom = Mathf.Clamp(Mathf.Min((Size.X - 2 * pad) / bounds.X, (Size.Y - pad - top) / bounds.Y), ZoomMin, 1f);
        Zoom = zoom;
        var spare = new Vector2(Size.X - bounds.X * zoom, Size.Y - top - bounds.Y * zoom);
        ScrollOffset = min * zoom - new Vector2(Mathf.Max(pad, spare.X / 2), top + pad);
        return true;
    }

    /// <summary>Scrolls so that the node is in the middle of the view.</summary>
    public void CenterOn(string nodeId)
    {
        if (GetGraphNode(nodeId) is not { } node) return;
        ScrollOffset = (node.PositionOffset + node.Size / 2) * Zoom - Size / 2;
    }

    /// <summary>Marks the node the preview is currently at (null clears the mark).</summary>
    public void Highlight(string? nodeId)
    {
        _highlight = nodeId;
        foreach (var gn in GetChildren().OfType<GraphNode>())
            Style(gn, gn.GetMeta("kind").AsString(), _idByName[gn.Name] == nodeId);
    }

    /// <summary>The node currently marked by <see cref="Highlight"/>.</summary>
    public string? HighlightedNodeId => _highlight;

    /// <summary>Fills a menu with the node kinds and the registered custom node types. Item metadata holds the kind (and custom type).</summary>
    public void FillAddMenu(PopupMenu menu)
    {
        menu.Clear();
        foreach (var kind in NodeKinds.All.Where(k => k != NodeKinds.Custom))
        {
            menu.AddItem(kind);
            menu.SetItemMetadata(menu.ItemCount - 1, kind);
        }
        foreach (var handler in _registry?.NodeHandlers.OrderBy(h => h.Type, StringComparer.Ordinal) ?? Enumerable.Empty<INodeHandler>())
        {
            menu.AddItem("custom: " + handler.Type);
            menu.SetItemMetadata(menu.ItemCount - 1, NodeKinds.Custom + ":" + handler.Type);
        }
    }

    /// <summary>Adds a node of <paramref name="kind"/> at a position in graph space (next to the selection when null) and selects it.</summary>
    /// <returns>The new node id, or null when the model refused.</returns>
    public string? AddNodeAt(string kind, string? customType = null, Vector2? graphPosition = null)
    {
        if (_editor is null) return null;
        try
        {
            var position = graphPosition is { } p ? new NodePosition(p.X, p.Y) : (NodePosition?)null;
            var id = _editor.AddNode(kind, null, position, customType);
            SelectNode(id);
            NodeSelectedById?.Invoke(id);
            return id;
        }
        catch (DialogException e)
        {
            ErrorRaised?.Invoke(e.Message);
            return null;
        }
    }

    /// <summary>Handles a pick of an add-menu item (metadata <c>kind</c> or <c>custom:type</c>).</summary>
    public string? AddFromMenuValue(string value, Vector2? graphPosition = null)
    {
        var colon = value.IndexOf(':');
        return colon < 0 ? AddNodeAt(value, null, graphPosition) : AddNodeAt(value[..colon], value[(colon + 1)..], graphPosition);
    }

    private void OnMenuId(long id) => AddFromMenuValue(_menu.GetItemMetadata(_menu.GetItemIndex((int)id)).AsString(), _menuGraphPosition);

    // ---- gesture handlers (internal so tests can simulate the GraphEdit signals)

    internal void HandleConnectionRequest(string fromName, int fromPort, string toName, int toPort)
    {
        if (_editor is null || !_idByName.TryGetValue(fromName, out var from) || !_idByName.TryGetValue(toName, out var to)) return;
        var ports = GraphPorts.OutputsOf(_editor.Graph.FindNode(from)!, _editor.Graph.Id);
        if (fromPort < 0 || fromPort >= ports.Count) return;
        Try(() => _editor.Connect(from, ports[fromPort].PortId, to));
    }

    internal void HandleDisconnectionRequest(string fromName, int fromPort, string toName, int toPort)
    {
        if (_editor is null || !_idByName.TryGetValue(fromName, out var from)) return;
        var ports = GraphPorts.OutputsOf(_editor.Graph.FindNode(from)!, _editor.Graph.Id);
        if (fromPort < 0 || fromPort >= ports.Count) return;
        Try(() => _editor.Connect(from, ports[fromPort].PortId, null));
    }

    internal void HandleDeleteRequest(IEnumerable<string> names)
    {
        if (_editor is null) return;
        var entry = _editor.Graph.EntryNodeId;
        var ids = names.Where(_idByName.ContainsKey).Select(n => _idByName[n]).OrderBy(id => id == entry ? 1 : 0).ToList();
        if (ids.Count == 0) return;
        Try(() => _editor.Batch(ids.Count == 1 ? $"Remove node '{ids[0]}'" : $"Remove {ids.Count} nodes", e =>
        {
            foreach (var id in ids) e.RemoveNode(id);
        }));
    }

    /// <summary>Stores the positions of every node that was dragged (one undo step for a multi-selection).</summary>
    internal void HandleEndNodeMove()
    {
        if (_editor is null) return;
        var moved = new List<(string Id, NodePosition Position)>();
        foreach (var gn in GetChildren().OfType<GraphNode>())
        {
            var id = _idByName[gn.Name];
            var now = new NodePosition(gn.PositionOffset.X, gn.PositionOffset.Y);
            if (!_editor.Graph.Layout.TryGetValue(id, out var stored) || stored != now) moved.Add((id, now));
        }
        if (moved.Count == 0) return;
        Try(() => _editor.Batch(moved.Count == 1 ? $"Move node '{moved[0].Id}'" : $"Move {moved.Count} nodes", e =>
        {
            foreach (var (id, position) in moved) e.MoveNode(id, position);
        }));
    }

    internal void HandleNodeSelected(string name)
    {
        if (_rebuilding || _editor is null || !_idByName.TryGetValue(name, out var id)) return;
        _editor.SelectedNodeId = id;
        NodeSelectedById?.Invoke(id);
    }

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (DialogException e)
        {
            ErrorRaised?.Invoke(e.Message);
            Rebuild();
        }
    }

    // ---- drawing

    private GraphNode BuildNode(DialogGraph graph, DialogNode node, string name, int index)
    {
        var gn = new GraphNode { Name = name, Title = (graph.EntryNodeId == node.Id ? "> " : "") + node.Id + "  [" + KindOf(node) + "]" };
        gn.SetMeta("kind", node.Kind);
        gn.AddThemeColorOverride("title_color", Colors.White);
        gn.TooltipText = node.Comment;
        gn.PositionOffset = graph.Layout.TryGetValue(node.Id, out var p) ? new Vector2(p.X, p.Y) : _arranged.TryGetValue(node.Id, out var a) ? a : new Vector2(index % 5 * 300, index / 5 * 220);
        var body = new Label { Text = NodeSummary.Describe(node), CustomMinimumSize = new Vector2(EditorUi.Px(190), 0), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        gn.AddChild(body);
        gn.SetSlot(0, true, 0, Colors.White, false, 0, Colors.White);
        var outputs = GraphPorts.OutputsOf(node, graph.Id);
        for (var i = 0; i < outputs.Count; i++)
        {
            gn.AddChild(new Label { Text = outputs[i].Label, HorizontalAlignment = HorizontalAlignment.Right, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(EditorUi.Px(220), 0) });
            gn.SetSlot(i + 1, false, 0, Colors.White, true, 0, Colors.White);
        }
        Style(gn, node.Kind, node.Id == _highlight);
        return gn;
    }

    private static string KindOf(DialogNode node) => node is CustomNode c ? c.Type : node.Kind;

    private static void Style(GraphNode gn, string kind, bool highlighted)
    {
        var color = KindColors.GetValueOrDefault(kind, KindColors[NodeKinds.Custom]);
        foreach (var slot in new[] { "titlebar", "titlebar_selected" })
        {
            var box = new StyleBoxFlat { BgColor = slot == "titlebar" ? color : color.Lightened(0.25f) };
            box.SetContentMarginAll(4);
            box.CornerRadiusTopLeft = box.CornerRadiusTopRight = 4;
            gn.AddThemeStyleboxOverride(slot, box);
        }
        foreach (var slot in new[] { "panel", "panel_selected" })
        {
            var box = new StyleBoxFlat { BgColor = EditorUi.ThemeColor("dark_color_2", new Color(0.14f, 0.14f, 0.16f)) with { A = 1f } };
            box.SetContentMarginAll(4);
            if (highlighted)
            {
                box.BorderColor = new Color(1f, 0.85f, 0.2f);
                box.SetBorderWidthAll(3);
            }
            gn.AddThemeStyleboxOverride(slot, box);
        }
    }
}
#endif
