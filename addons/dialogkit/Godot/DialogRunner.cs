using System;
using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Node that drives one dialog session and exposes it as Godot signals, for C# and GDScript UIs.
/// The engine is injected with <see cref="Initialize"/>. Session calls are awaited on the main thread
/// and failures are reported through <see cref="DialogError"/> instead of being thrown.
/// </summary>
[GlobalClass]
public partial class DialogRunner : Node
{
    public const string PlayerNameKey = "dialogkit.speaker.player";
    public const string NarratorNameKey = "dialogkit.speaker.narrator";

    /// <summary>Scene tree group every runner joins while it is in the tree (used by the runtime MCP bridge).</summary>
    public const string GroupName = "dialogkit_runners";

    /// <summary>A line is to be displayed; call <see cref="Advance"/> to continue.</summary>
    [Signal] public delegate void LineShownEventHandler(string speakerId, string speakerName, string text, bool aiGenerated);
    /// <summary>Options to pick from; <paramref name="options"/> holds {id, text, enabled, reason} dictionaries.</summary>
    [Signal] public delegate void ChoicesPresentedEventHandler(string prompt, GArray options);
    /// <summary>The dialog ended; outcome is empty when none was set.</summary>
    [Signal] public delegate void DialogEndedEventHandler(string outcome);
    /// <summary>A bus event of the current session (lifecycle or content-defined).</summary>
    [Signal] public delegate void DialogEventRaisedEventHandler(string name, GDictionary payload);
    /// <summary>The session or runner failed; the dialog is left as it was.</summary>
    [Signal] public delegate void DialogErrorEventHandler(string message);

    /// <summary>A voice file belongs to the step just shown (line or choice prompt). Emitted after <c>LineShown</c> / <c>ChoicesPresented</c>.</summary>
    [Signal] public delegate void VoiceRequestedEventHandler(string path);
    /// <summary>The runner's voice player finished the clip (not emitted when it is stopped early).</summary>
    [Signal] public delegate void VoiceFinishedEventHandler();

    private IDialogEngine? _engine;
    private Callable _finishedCallable;
    private Node? _playingPlayer;
    private IDisposable? _subscription;
    private DialogStep? _lastStep;

    /// <summary>Optional AudioStreamPlayer, AudioStreamPlayer2D or AudioStreamPlayer3D (path relative to the runner) that plays voice files.</summary>
    [Export] public NodePath VoicePlayer { get; set; } = new();

    /// <summary>When true (and <see cref="VoicePlayer"/> is set) a step's voice file is played as soon as the step is shown.</summary>
    [Export] public bool AutoPlayVoice { get; set; } = true;

    /// <summary>The current session, or null.</summary>
    public IDialogSession? Session { get; private set; }

    /// <summary>True while a session exists and has not ended.</summary>
    public bool IsRunning => Session is { IsFinished: false };

    /// <summary>The state of the current session for a save game (see <see cref="DialogSaveFile"/>), or null when no dialog was started.</summary>
    public DialogSnapshot? Snapshot() => Session is { Current: not null } s ? s.Snapshot() : null;

    /// <summary>Supplies the engine; must be called before starting a dialog.</summary>
    public void Initialize(IDialogEngine engine) => _engine = engine;

    public void StartDialog(string playerId, string graphId, string locale = "") =>
        Begin(e => e.CreateSession(playerId, graphId, ResolveLocale(locale)), s => s.StartAsync());

    public void StartForCharacter(string playerId, string characterId, string locale = "") =>
        Begin(e => e.CreateSessionForCharacter(playerId, characterId, ResolveLocale(locale)), s => s.StartAsync());

    /// <summary>
    /// Restores a saved session and shows its current step (the session's own current step if it has one,
    /// otherwise the snapshot's node is entered).
    /// </summary>
    public void Restore(DialogSnapshot snapshot) =>
        Begin(e => e.Restore(snapshot), s => s.Current is { } c ? Task.FromResult(c) : s.StartAsync(snapshot.NodeId));

    public void Advance() => _ = Drive(s => s.AdvanceAsync());

    public void Choose(string optionId) => _ = Drive(s => s.ChooseAsync(optionId));

    public override void _EnterTree() => AddToGroup(GroupName);

    public override void _ExitTree()
    {
        StopVoice();
        Unsubscribe();
    }

    private static string ResolveLocale(string locale) => locale.Length > 0 ? locale : TranslationServer.GetLocale();

    private void Begin(Func<IDialogEngine, IDialogSession> create, Func<IDialogSession, Task<DialogStep>> first)
    {
        if (_engine == null) { Report("DialogRunner has no engine; call Initialize first."); return; }
        Unsubscribe();
        try
        {
            Session = create(_engine);
        }
        catch (Exception e)
        {
            Session = null;
            Report(e.Message);
            return;
        }
        var id = Session.SessionId;
        _subscription = _engine.Services.Events.Subscribe(null, e => Forward(id, e));
        _ = Drive(first);
    }

    private void Forward(string sessionId, DialogEvent e)
    {
        if (e.Context.SessionId != sessionId) return;
        EmitSignal(SignalName.DialogEventRaised, e.Name, VariantConversion.ToDictionary(e.Payload));
    }

    private async Task Drive(Func<IDialogSession, Task<DialogStep>> call)
    {
        var session = Session;
        if (session == null) { Report("No dialog is running."); return; }
        try
        {
            Present(session, await call(session));
        }
        catch (Exception e)
        {
            Report(e.Message);
        }
    }

    private void Present(IDialogSession session, DialogStep step)
    {
        _lastStep = step;
        StopVoice();
        switch (step)
        {
            case LineStep l:
                EmitSignal(SignalName.LineShown, l.SpeakerId, SpeakerName(session, l.SpeakerId), l.Text, l.IsAiGenerated);
                RequestVoice(l.VoicePath);
                break;
            case ChoiceStep c:
                EmitSignal(SignalName.ChoicesPresented, c.Prompt ?? "", VariantConversion.OptionsToArray(c.Options));
                RequestVoice(c.PromptVoicePath);
                break;
            case EndStep e:
                Unsubscribe();
                EmitSignal(SignalName.DialogEnded, e.Outcome ?? "");
                break;
        }
    }

    private void RequestVoice(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        EmitSignal(SignalName.VoiceRequested, path);
        if (AutoPlayVoice) PlayVoice(path);
    }

    /// <summary>
    /// Re-evaluates the current step after something outside the dialog changed (a variable, standing, a quest) and
    /// shows it again when it differs: <c>LineShown</c> / <c>ChoicesPresented</c> (and <c>VoiceRequested</c>) are emitted
    /// once more. Nothing is emitted when the step is unchanged, no dialog is running, or the dialog already ended.
    /// </summary>
    public void Refresh()
    {
        var session = Session;
        if (session is not { IsFinished: false }) return;
        try
        {
            var step = session.Refresh();
            if (_lastStep is not null && StepEquals(_lastStep, step)) return;
            Present(session, step);
        }
        catch (Exception e)
        {
            Report(e.Message);
        }
    }

    private static bool StepEquals(DialogStep a, DialogStep b) => a switch
    {
        ChoiceStep ca when b is ChoiceStep cb =>
            ca.NodeId == cb.NodeId && ca.Prompt == cb.Prompt && ca.PromptVoicePath == cb.PromptVoicePath
            && ca.Options.SequenceEqual(cb.Options),
        _ => a.Equals(b),
    };

    /// <summary>Starts playing the audio file at <paramref name="path"/> on <see cref="VoicePlayer"/>. Returns false when there is no player or no loadable stream.</summary>
    public bool PlayVoice(string path)
    {
        StopVoice();
        var player = ResolvePlayer();
        var stream = GodotVoice.Load(path);
        if (player is null || stream is null) return false;
        player.Set("stream", stream);
        _finishedCallable = Callable.From(OnVoiceFinished);
        player.Connect("finished", _finishedCallable);
        _playingPlayer = player;
        player.Call("play");
        return true;
    }

    /// <summary>Stops the voice that is playing, if any. <c>VoiceFinished</c> is not emitted for it.</summary>
    public void StopVoice()
    {
        if (_playingPlayer is null) return;
        var player = _playingPlayer;
        _playingPlayer = null;
        if (!GodotObject.IsInstanceValid(player)) return;
        if (player.IsConnected("finished", _finishedCallable)) player.Disconnect("finished", _finishedCallable);
        player.Call("stop");
    }

    private void OnVoiceFinished()
    {
        if (_playingPlayer is { } player && GodotObject.IsInstanceValid(player) && player.IsConnected("finished", _finishedCallable))
            player.Disconnect("finished", _finishedCallable);
        _playingPlayer = null;
        EmitSignal(SignalName.VoiceFinished);
    }

    private Node? ResolvePlayer()
    {
        if (VoicePlayer.IsEmpty) return null;
        var node = GetNodeOrNull(VoicePlayer);
        return node is AudioStreamPlayer or AudioStreamPlayer2D or AudioStreamPlayer3D ? node : null;
    }

    private static string SpeakerName(IDialogSession session, string speakerId)
    {
        var ctx = session.Context;
        var localizer = ctx.Services.Localizer;
        return speakerId switch
        {
            Speakers.Player => localizer.Translate(new LocalizedText(PlayerNameKey, "You"), ctx.Locale),
            Speakers.Narrator => localizer.Translate(new LocalizedText(NarratorNameKey, ""), ctx.Locale),
            _ => ctx.Services.Content.GetCharacter(speakerId) is { } ch
                ? localizer.Translate(ch.Name, ctx.Locale)
                : speakerId,
        };
    }

    private void Report(string message)
    {
        GD.PushWarning("DialogKit: " + message);
        EmitSignal(SignalName.DialogError, message);
    }

    private void Unsubscribe()
    {
        _subscription?.Dispose();
        _subscription = null;
    }
}
