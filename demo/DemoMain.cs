using System.Collections.Generic;
using DialogKit.GodotAdapters;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

namespace DemoGame;

/// <summary>
/// Demo scene root. Shows how a game wires DialogKit: it owns a <see cref="GameHost"/> (content, localization,
/// services), a <see cref="DialogRunner"/> node, and reacts to the runner's signals. The UI is built in code.
/// </summary>
public partial class DemoMain : Control
{
    public GameHost Game { get; private set; } = null!;
    public DialogRunner Runner { get; private set; } = null!;
    public Label SpeakerLabel { get; private set; } = null!;
    public Label LineLabel { get; private set; } = null!;
    public VBoxContainer ChoicesBox { get; private set; } = null!;
    public Button ContinueButton { get; private set; } = null!;
    public ShopPanelStub ShopPanel { get; private set; } = null!;
    public RewardToast Toast { get; private set; } = null!;
    public string Locale { get; private set; } = "en";
    public string LastOutcome { get; private set; } = "";
    public string LastError { get; private set; } = "";
    public string LastVoicePath { get; private set; } = "";
    public AudioStreamPlayer VoicePlayer { get; private set; } = null!;

    private Label _status = null!;
    private RichTextLabel _eventLog = null!;
    private Label _endLabel = null!;
    private Button _localeButton = null!;

    public override void _Ready()
    {
        Game = GameHost.Create();
        foreach (var issue in Game.LoadIssues) GD.PushWarning($"Demo content: {issue.Code} {issue.Message}");

        Runner = new DialogRunner { Name = "DialogRunner" };
        AddChild(Runner);
        Runner.Initialize(Game.Engine);
        VoicePlayer = GetNode<AudioStreamPlayer>("VoicePlayer");
        Runner.VoicePlayer = Runner.GetPathTo(VoicePlayer);
        Runner.VoiceRequested += path => LastVoicePath = path;
        Runner.LineShown += OnLine;
        Runner.ChoicesPresented += OnChoices;
        Runner.DialogEnded += OnEnded;
        Runner.DialogEventRaised += OnEvent;
        Runner.DialogError += msg => { LastError = msg; _endLabel.Text = "Error: " + msg; };

        BuildUi();
        RefreshStatus();
    }

    /// <summary>Starts the default dialog of a character (what a click on a picker button does).</summary>
    public void StartTalk(string characterId)
    {
        ClearChoices();
        _endLabel.Text = "";
        LastOutcome = "";
        Runner.StartForCharacter(GameHost.PlayerId, characterId, Locale);
        RefreshStatus();
    }

    public void SetLocale(string locale)
    {
        Locale = locale;
        _localeButton.Text = "Language: " + locale.ToUpperInvariant();
        RefreshStatus();
    }

    // ---- runner signals

    private void OnLine(string speakerId, string speakerName, string text, bool aiGenerated)
    {
        ClearChoices();
        SpeakerLabel.Text = speakerName;
        LineLabel.Text = aiGenerated ? text + "  (AI)" : text;
        ContinueButton.Visible = true;
        RefreshStatus();
    }

    private void OnChoices(string prompt, GArray options)
    {
        ClearChoices();
        ContinueButton.Visible = false;
        if (prompt.Length > 0) LineLabel.Text = prompt;
        foreach (var variant in options)
        {
            var o = variant.AsGodotDictionary();
            var id = o["id"].AsString();
            var enabled = o["enabled"].AsBool();
            var button = new Button { Text = o["text"].AsString(), Disabled = !enabled, Alignment = HorizontalAlignment.Left };
            button.SetMeta("option_id", id);
            if (!enabled)
            {
                button.Modulate = new Color(1, 1, 1, 0.5f);
                button.TooltipText = o["reason"].AsString();
            }
            else
            {
                button.Pressed += () => Runner.Choose(id);
            }
            ChoicesBox.AddChild(button);
        }
        RefreshStatus();
    }

    private void OnEnded(string outcome)
    {
        ClearChoices();
        ContinueButton.Visible = false;
        LastOutcome = outcome;
        _endLabel.Text = outcome.Length > 0 ? $"[Conversation ended: {outcome}]" : "[Conversation ended]";
        RefreshStatus();
    }

    /// <summary>The game's reactions to content-defined events.</summary>
    private void OnEvent(string name, GDictionary payload)
    {
        if (name is "node.entered" or "line.shown") return;   // lifecycle noise
        var parts = new List<string>();
        foreach (var key in payload.Keys) parts.Add($"{key}={payload[key]}");
        _eventLog.AppendText($"{name} {{{string.Join(", ", parts)}}}\n");

        switch (name)
        {
            case "shop.open":
                ShopPanel.Open(Str(payload, "shop"), Num(payload, "discount"));
                break;
            case "quest.reward":
                Toast.ShowReward(Num(payload, "gold"), Str(payload, "item"));
                break;
        }
        RefreshStatus();
    }

    private static string Str(GDictionary d, string key) => d.ContainsKey(key) ? d[key].AsString() : "";
    private static double Num(GDictionary d, string key) => d.ContainsKey(key) ? d[key].AsDouble() : 0;

    private void ClearChoices()
    {
        foreach (var child in ChoicesBox.GetChildren())
        {
            ChoicesBox.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void RefreshStatus() => _status.Text = Game.DescribeWorld(Locale);

    // ---- UI construction

    private void BuildUi()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 12);
        AddChild(margin);

        var split = new HBoxContainer();
        split.AddThemeConstantOverride("separation", 16);
        margin.AddChild(split);

        // Left column: pickers + dialog.
        var left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        left.AddThemeConstantOverride("separation", 10);
        split.AddChild(left);

        var pickers = new HBoxContainer();
        left.AddChild(pickers);
        pickers.AddChild(new Label { Text = "Talk to:" });
        foreach (var id in GameHost.CharacterIds)
        {
            var character = Game.Content.GetCharacter(id);
            var name = character is null ? id : Game.Translate(character.Name, "en");
            var button = new Button { Text = name, Name = "Talk_" + id };
            var captured = id;
            button.Pressed += () => StartTalk(captured);
            pickers.AddChild(button);
        }

        SpeakerLabel = new Label { Name = "Speaker" };
        SpeakerLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.8f, 0.4f));
        SpeakerLabel.AddThemeFontSizeOverride("font_size", 24);
        left.AddChild(SpeakerLabel);

        LineLabel = new Label { Name = "Line", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 90) };
        LineLabel.AddThemeFontSizeOverride("font_size", 20);
        left.AddChild(LineLabel);

        ChoicesBox = new VBoxContainer { Name = "Choices" };
        left.AddChild(ChoicesBox);

        ContinueButton = new Button { Text = "Continue", Name = "Continue", Visible = false };
        ContinueButton.Pressed += () => Runner.Advance();
        left.AddChild(ContinueButton);

        _endLabel = new Label { Name = "EndLabel" };
        left.AddChild(_endLabel);

        ShopPanel = new ShopPanelStub { Name = "ShopPanel" };
        left.AddChild(ShopPanel);

        Toast = new RewardToast { Name = "RewardToast" };
        left.AddChild(Toast);

        // Right column: locale toggle, world state, event log.
        var right = new VBoxContainer { CustomMinimumSize = new Vector2(380, 0) };
        right.AddThemeConstantOverride("separation", 10);
        split.AddChild(right);

        _localeButton = new Button { Text = "Language: EN", Name = "LocaleToggle" };
        _localeButton.Pressed += () => SetLocale(Locale == "en" ? "de" : "en");
        right.AddChild(_localeButton);

        _status = new Label { Name = "Status" };
        right.AddChild(_status);

        right.AddChild(new HSeparator());
        right.AddChild(new Label { Text = "Event log" });
        _eventLog = new RichTextLabel { Name = "EventLog", ScrollFollowing = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 160) };
        var logBox = new StyleBoxFlat { BgColor = new Color(0.16f, 0.16f, 0.18f) };
        logBox.SetContentMarginAll(8);
        _eventLog.AddThemeStyleboxOverride("normal", logBox);
        right.AddChild(_eventLog);
    }
}
