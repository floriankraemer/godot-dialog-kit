using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

public sealed partial class GraphEditor
{
    /// <summary>Adds a node of <paramref name="kind"/> and returns its id (generated like <c>line_3</c> when null).</summary>
    public string AddNode(string kind, string? id = null, NodePosition? position = null, string? customType = null)
    {
        var g = _graph;
        if (id is not null) ValidateNewNodeId(g, id);
        var nodeId = id ?? GenerateNodeId(g, kind);
        var node = NodeFactory.Create(kind, nodeId, customType);
        if (node is ChoiceNode choice)
        {
            var used = AllOptionIds(g);
            node = choice with { Options = choice.Options.Select(o => o with { Id = NextOptionId(used) }).ToList() };
        }

        var at = position ?? PositionNextToAnchor(g);
        Edit($"Add {kind} node '{nodeId}'", new[] { nodeId }, graph => graph with
        {
            Nodes = graph.Nodes.Append(node).ToList(),
            Layout = WithLayout(graph, nodeId, at),
            EntryNodeId = graph.Nodes.Count == 0 || graph.EntryNodeId.Length == 0 ? nodeId : graph.EntryNodeId,
        });
        return nodeId;
    }

    /// <summary>Replaces the node that has the same id. Targets are not checked; use the validator for dangling ones.</summary>
    public void ReplaceNode(DialogNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        RequireNode(_graph, node.Id);
        Edit($"Edit node '{node.Id}'", new[] { node.Id }, g => ReplaceInGraph(g, node));
    }

    /// <summary>Removes a node and clears every reference to it. The entry node can only go when it is the last node.</summary>
    public void RemoveNode(string id)
    {
        var g = _graph;
        RequireNode(g, id);
        if (g.EntryNodeId == id && g.Nodes.Count > 1)
            throw new DialogException($"Node '{id}' is the entry node. Set another entry node before removing it.");

        var affected = new List<string> { id };
        var nodes = new List<DialogNode>();
        foreach (var node in g.Nodes.Where(n => n.Id != id))
        {
            var cleared = NodeReferences.Retarget(node, g.Id, id, null);
            if (!ReferenceEquals(cleared, node)) affected.Add(node.Id);
            nodes.Add(cleared);
        }

        Edit($"Remove node '{id}'", affected, graph => graph with
        {
            Nodes = nodes,
            EntryNodeId = graph.EntryNodeId == id ? "" : graph.EntryNodeId,
            Layout = graph.Layout.Where(kv => kv.Key != id).ToDictionary(kv => kv.Key, kv => kv.Value),
        });
    }

    /// <summary>Changes a node id and every reference to it (targets, jumps, layout, entry).</summary>
    public void RenameNode(string oldId, string newId)
    {
        var g = _graph;
        RequireNode(g, oldId);
        if (oldId == newId) return;
        ValidateNewNodeId(g, newId);

        var affected = new List<string> { newId };
        var nodes = new List<DialogNode>();
        foreach (var node in g.Nodes)
        {
            var updated = NodeReferences.Retarget(node, g.Id, oldId, newId);
            if (!ReferenceEquals(updated, node) && node.Id != oldId) affected.Add(node.Id);
            nodes.Add(node.Id == oldId ? updated with { Id = newId } : updated);
        }

        Edit($"Rename node '{oldId}' to '{newId}'", affected, graph =>
        {
            var layout = graph.Layout.ToDictionary(kv => kv.Key == oldId ? newId : kv.Key, kv => kv.Value);
            return graph with { Nodes = nodes, Layout = layout, EntryNodeId = graph.EntryNodeId == oldId ? newId : graph.EntryNodeId };
        });
    }

    /// <summary>Sets the editor position of a node.</summary>
    public void MoveNode(string id, NodePosition position)
    {
        RequireNode(_graph, id);
        Edit($"Move node '{id}'", new[] { id }, g => g with { Layout = WithLayout(g, id, position) });
    }

    /// <summary>Makes <paramref name="id"/> the node the dialog starts at.</summary>
    public void SetEntry(string id)
    {
        RequireNode(_graph, id);
        Edit($"Set entry node '{id}'", new[] { id, _graph.EntryNodeId }.Where(n => n.Length > 0), g => g with { EntryNodeId = id });
    }

    /// <summary>Sets the default speaker of the graph (null for none).</summary>
    public void SetCharacter(string? characterId) =>
        Edit("Set character", Array.Empty<string>(), g => g with { CharacterId = string.IsNullOrWhiteSpace(characterId) ? null : characterId });

    /// <summary>Replaces the dialog-scoped variable defaults.</summary>
    public void SetLocalVariables(ParamBag variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        Edit("Set local variables", Array.Empty<string>(), g => g with { LocalVariables = variables });
    }

    /// <summary>Lays all nodes out in columns by distance from the entry node (see <see cref="GraphLayouter"/>).</summary>
    public void AutoLayout(float columnWidth = DefaultColumnWidth, float rowHeight = 180)
    {
        if (columnWidth <= 0 || rowHeight <= 0) throw new DialogException("Column width and row height must be positive.");
        Edit("Auto layout", _graph.Nodes.Select(n => n.Id), g => g with { Layout = GraphLayouter.Compute(g, columnWidth, rowHeight) });
    }

    // ---- helpers

    private static DialogGraph ReplaceInGraph(DialogGraph g, DialogNode node) =>
        g with { Nodes = g.Nodes.Select(n => n.Id == node.Id ? node : n).ToList() };

    private static IReadOnlyDictionary<string, NodePosition> WithLayout(DialogGraph g, string id, NodePosition position)
    {
        var layout = g.Layout.ToDictionary(kv => kv.Key, kv => kv.Value);
        layout[id] = position;
        return layout;
    }

    private NodePosition PositionNextToAnchor(DialogGraph g)
    {
        var anchor = SelectedNodeId is not null && g.FindNode(SelectedNodeId) is not null
            ? SelectedNodeId
            : (g.Nodes.Count > 0 ? g.Nodes[^1].Id : null);
        return anchor is not null && g.Layout.TryGetValue(anchor, out var p) ? new NodePosition(p.X + DefaultColumnWidth, p.Y) : new NodePosition(0, 0);
    }

    private static DialogNode RequireNode(DialogGraph g, string id) =>
        g.FindNode(id ?? "") ?? throw new DialogException($"Node '{id}' does not exist in graph '{g.Id}'.");

    private static void ValidateNewNodeId(DialogGraph g, string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new DialogException($"'{id}' is not a valid node id: it must be non-empty and contain no whitespace.");
        if (g.FindNode(id) is not null) throw new DialogException($"A node '{id}' already exists in graph '{g.Id}'.");
    }

    private static string GenerateNodeId(DialogGraph g, string kind)
    {
        for (var n = 1; ; n++)
        {
            var id = $"{kind}_{n}";
            if (g.FindNode(id) is null) return id;
        }
    }

    /// <summary>Validates a connection target: null and "" (unconnected) pass, anything else must be a node.</summary>
    private static void RequireTarget(DialogGraph g, string? target)
    {
        if (!string.IsNullOrEmpty(target)) RequireNode(g, target);
    }
}
