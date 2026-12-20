using System;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;

namespace DialogKit.Ai;

public sealed class AiLineSynthesizerOptions
{
    /// <summary>Provider model id; null = provider default.</summary>
    public string? Model { get; init; }
    /// <summary>Sampling temperature; null = provider default (some models reject explicit values).</summary>
    public double? Temperature { get; init; }
}

/// <summary>Synthesizes the text of an <see cref="AiLineNode"/> from the persona, the transcript and the node's instruction.</summary>
public sealed class AiLineSynthesizer : ILineSynthesizer
{
    private static readonly (char Open, char Close)[] QuotePairs =
        { ('"', '"'), ('\u201C', '\u201D'), ('\u201E', '\u201C'), ('\u00AB', '\u00BB'), ('\u201E', '\u201D') };

    private readonly IDialogAiProvider _provider;
    private readonly IPersonaPromptBuilder _prompts;
    private readonly AiLineSynthesizerOptions _options;

    public AiLineSynthesizer(IDialogAiProvider provider, IPersonaPromptBuilder prompts, AiLineSynthesizerOptions? options = null)
    {
        _provider = provider;
        _prompts = prompts;
        _options = options ?? new AiLineSynthesizerOptions();
    }

    public async Task<string> SynthesizeAsync(AiLineNode node, DialogContext context, CancellationToken ct = default)
    {
        var input = PromptInputFactory.From(context, RelevantQuestCollector.Collect(context.Graph));
        var instruction = BuildInstruction(node.Instruction);
        var request = new AiRequest(_prompts.BuildSystemPrompt(input), TranscriptMessages.Build(context, instruction))
        {
            MaxTokens = node.MaxTokens,
            Temperature = _options.Temperature,
            Model = _options.Model,
        };

        var response = await _provider.CompleteAsync(request, ct).ConfigureAwait(false);
        var line = Clean(response.Text);
        if (line.Length == 0) throw new DialogAiException("The AI returned an empty line.");
        return line;
    }

    /// <summary>The user-turn text asking for the next line, with the authored goal when given.</summary>
    public static string BuildInstruction(string? instruction) =>
        string.IsNullOrWhiteSpace(instruction) ? "Say your next line." : "Say your next line. Goal: " + instruction.Trim();

    /// <summary>Trim, keep the first paragraph, strip wrapping quotes.</summary>
    internal static string Clean(string? text)
    {
        var t = (text ?? "").Trim();
        var cut = t.IndexOf("\n\n", StringComparison.Ordinal);
        var crlf = t.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (crlf >= 0 && (cut < 0 || crlf < cut)) cut = crlf;
        if (cut >= 0) t = t[..cut].Trim();
        return StripQuotes(t);
    }

    private static string StripQuotes(string t)
    {
        foreach (var (open, close) in QuotePairs)
        {
            if (t.Length < 2 || t[0] != open || t[^1] != close) continue;
            var inner = t[1..^1];
            if (inner.Contains(open) || inner.Contains(close)) continue; // quotes inside: not a wrapper
            return inner.Trim();
        }
        return t;
    }
}
