using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

public sealed partial class GraphEditor
{
    /// <summary>
    /// Connects an output port to a node (null disconnects). Ports: <c>next</c>, <c>option:&lt;id&gt;</c>,
    /// <c>route:&lt;index&gt;</c>, <c>default</c>, <c>jump</c>. A disconnected branch route keeps its condition with an empty target.
    /// </summary>
    public void Connect(string fromNodeId, string portId, string? toNodeId)
    {
        var g = _graph;
        var node = RequireNode(g, fromNodeId);
        RequireTarget(g, toNodeId);
        var updated = Rewire(node, portId ?? "", toNodeId);
        Edit($"Connect '{fromNodeId}' {portId}", new[] { fromNodeId, toNodeId ?? fromNodeId }, graph => ReplaceInGraph(graph, updated));
    }

    /// <summary>Sets where a jump node continues. <paramref name="graphId"/> null means this graph.</summary>
    public void SetJump(string nodeId, string? graphId, string? targetNodeId)
    {
        var g = _graph;
        if (RequireNode(g, nodeId) is not JumpNode jump)
            throw new DialogException($"Node '{nodeId}' is not a jump node.");
        var otherGraph = string.IsNullOrWhiteSpace(graphId) ? null : graphId;
        if (otherGraph is null || otherGraph == g.Id) RequireTarget(g, targetNodeId);
        Edit($"Set jump '{nodeId}'", new[] { nodeId }, graph => ReplaceInGraph(graph, jump with { GraphId = otherGraph, NodeId = targetNodeId }));
    }

    private static DialogNode Rewire(DialogNode node, string port, string? to)
    {
        switch (node)
        {
            case LineNode n when port == GraphPorts.Next: return n with { Next = to };
            case AiLineNode n when port == GraphPorts.Next: return n with { Next = to };
            case ActionNode n when port == GraphPorts.Next: return n with { Next = to };
            case CustomNode n when port == GraphPorts.Next: return n with { Next = to };
            case JumpNode j when port == GraphPorts.Jump: return j with { NodeId = to };
            case ChoiceNode c when port.StartsWith(GraphPorts.OptionPrefix, StringComparison.Ordinal):
                var optionId = port[GraphPorts.OptionPrefix.Length..];
                if (c.Options.All(o => o.Id != optionId)) break;
                return c with { Options = c.Options.Select(o => o.Id == optionId ? o with { Target = to } : o).ToList() };
            case BranchNode b when port == GraphPorts.Default: return b with { DefaultTarget = to };
            case BranchNode b when port.StartsWith(GraphPorts.RoutePrefix, StringComparison.Ordinal):
                if (!int.TryParse(port[GraphPorts.RoutePrefix.Length..], out var index) || index < 0 || index >= b.Routes.Count) break;
                return b with { Routes = b.Routes.Select((r, i) => i == index ? r with { Target = to ?? "" } : r).ToList() };
        }

        var available = GraphPorts.OutputsOf(node).Select(p => p.PortId).ToList();
        throw new DialogException($"Node '{node.Id}' ({node.Kind}) has no port '{port}'. Available ports: {(available.Count == 0 ? "none" : string.Join(", ", available))}.");
    }
}
