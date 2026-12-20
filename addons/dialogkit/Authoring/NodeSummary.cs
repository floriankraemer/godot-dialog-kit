using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>Short multi-line text describing a node, for node bodies in graph views and MCP output.</summary>
public static partial class NodeSummary
{
    private const int PreviewLength = 60;

    public static string Describe(DialogNode node) => string.Join("\n", Lines(node));

    private static IEnumerable<string> Lines(DialogNode node)
    {
        switch (node)
        {
            case LineNode l:
                yield return l.Speaker ?? "(default speaker)";
                yield return Preview(l.Text);
                break;
            case ChoiceNode c:
                if (c.Prompt is { IsEmpty: false } p) yield return Preview(p);
                yield return $"{c.Options.Count} option(s)";
                break;
            case BranchNode b:
                yield return $"{b.Routes.Count} route(s)" + (b.DefaultTarget is null ? "" : " + default");
                break;
            case ActionNode a:
                foreach (var e in a.Effects) yield return EffectFormatter.Format(e);
                foreach (var ev in a.Events) yield return EventLine(ev);
                if (a.Effects.Count + a.Events.Count == 0) yield return "(no effects)";
                break;
            case JumpNode j:
                yield return $"jump to {j.GraphId ?? "this graph"} / {j.NodeId ?? "entry"}";
                break;
            case AiLineNode ai:
                yield return ai.Speaker ?? "(default speaker)";
                yield return "AI: " + Truncate(Collapse(ai.Instruction));
                yield return "fallback: " + Preview(ai.Fallback);
                break;
            case EndNode e:
                yield return e.Outcome is null ? "(no outcome)" : "outcome: " + e.Outcome;
                foreach (var ev in e.Events) yield return EventLine(ev);
                break;
            case CustomNode cu:
                yield return cu.Type;
                if (cu.Params.Count > 0) yield return Truncate(cu.Params.ToString());
                break;
            default:
                yield return node.Kind;
                break;
        }
    }

    private static string EventLine(EventDef e) => "event " + e.Name + (e.Payload.Count > 0 ? " " + e.Payload : "");

    private static string Preview(LocalizedText text)
    {
        var raw = text.Fallback.Length > 0 ? text.Fallback : text.Key;
        return raw.Length == 0 ? "(empty)" : Truncate(Collapse(raw));
    }

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Whitespace();

    private static string Collapse(string s) => Whitespace().Replace(s, " ").Trim();

    private static string Truncate(string s) => s.Length <= PreviewLength ? s : s[..PreviewLength] + "…";
}
