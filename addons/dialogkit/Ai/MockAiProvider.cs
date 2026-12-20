using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>Scripted provider for tests, demos and offline play. Records every request it receives.</summary>
public sealed partial class MockAiProvider : IDialogAiProvider
{
    private readonly Func<AiRequest, string> _responder;
    private readonly List<AiRequest> _requests = new();

    /// <summary>Answers with the given texts in order; throws <see cref="DialogAiException"/> when they run out.</summary>
    public MockAiProvider(params string[] responses)
    {
        var queue = new Queue<string>(responses);
        _responder = _ => queue.Count > 0 ? queue.Dequeue() : throw new DialogAiException("MockAiProvider has no scripted response left.");
    }

    public MockAiProvider(Func<AiRequest, string> responder) => _responder = responder;

    public string Name => "mock";
    public IReadOnlyList<AiRequest> Requests => _requests;

    public Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _requests.Add(request);
        return Task.FromResult(new AiResponse(_responder(request), "end_turn"));
    }

    [GeneratedRegex(@"\S+\s*", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Words();

    public async IAsyncEnumerable<string> StreamAsync(AiRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var text = (await CompleteAsync(request, ct).ConfigureAwait(false)).Text;
        foreach (Match m in Words().Matches(text))
        {
            ct.ThrowIfCancellationRequested();
            yield return m.Value;
        }
    }
}
