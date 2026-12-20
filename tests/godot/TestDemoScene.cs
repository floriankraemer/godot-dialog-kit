using System.Linq;
using DemoGame;
using Godot;

namespace DialogKit.GodotTests;

/// <summary>Integration test: the demo scene starts a conversation and reacts to its events.</summary>
public class TestDemoScene
{
    private static Button? Option(DemoMain demo, string id) =>
        demo.ChoicesBox.GetChildren().OfType<Button>().FirstOrDefault(b => (string)b.GetMeta("option_id") == id);

    public void Run(T t)
    {
        var packed = GD.Load<PackedScene>("res://demo/demo.tscn");
        t.Check(packed != null, "demo scene loads");
        if (packed == null) return;
        var demo = packed.Instantiate<DemoMain>();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(demo);
        try
        {
            t.Eq(demo.Game.LoadIssues.Count, 0, "demo content loads without issues");

            demo.StartTalk("mara_trader");
            t.Eq(demo.SpeakerLabel.Text, "Mara", "speaker name shown");
            t.Check(demo.LineLabel.Text.StartsWith("Welcome"), "first line shown (en)");
            t.Check(demo.ContinueButton.Visible, "continue button visible on a line");

            demo.Runner.Advance();
            t.Check(demo.ChoicesBox.GetChildCount() >= 4, "choices shown");
            t.Check(!demo.ContinueButton.Visible, "continue hidden on choices");
            var discount = Option(demo, "discount");
            t.Check(discount != null && discount.Disabled && discount.TooltipText.Length > 0, "disabled option has a reason tooltip");

            Option(demo, "browse")!.EmitSignal(BaseButton.SignalName.Pressed);
            t.Check(demo.ShopPanel.Visible, "shop panel opened by shop.open");
            t.Eq(demo.ShopPanel.ShopId, "general", "shop id from payload");

            demo.Runner.Advance();
            Option(demo, "leave")!.EmitSignal(BaseButton.SignalName.Pressed);
            demo.Runner.Advance();
            t.Eq(demo.LastOutcome, "goodbye", "dialog ended with outcome");
            t.Eq(demo.ChoicesBox.GetChildCount(), 0, "no choices after end");

            var voices = new System.Collections.Generic.List<string>();
            demo.Runner.VoiceRequested += path => voices.Add(path);
            demo.SetLocale("de");
            demo.StartTalk("old_fenn");
            t.Check(voices.Contains("res://demo/voice/de/dlg.fenn_main.greet.wav"), "german greeting voice requested");
            t.Eq(demo.SpeakerLabel.Text, "Der alte Fenn", "german speaker name");
            t.Check(demo.LineLabel.Text.StartsWith("Hmpf"), "german line");
            t.Eq(demo.LastError, "", "no runner errors");
            t.Check(demo.Game.Services.Voice is not null, "demo services carry a voice resolver");
            t.Eq(demo.Runner.GetNodeOrNull(demo.Runner.VoicePlayer), demo.VoicePlayer, "runner is wired to the scene's voice player");
        }
        finally
        {
            demo.GetParent().RemoveChild(demo);
            demo.Free();
        }
    }
}

/// <summary>Integration test: the demo resolves real voice files per locale through the engine.</summary>
public class TestDemoVoice
{
    public void Run(T t)
    {
        foreach (var locale in new[] { "en", "de" })
        {
            var game = DemoGame.GameHost.Create();
            var session = game.Engine.CreateSessionForCharacter(DemoGame.GameHost.PlayerId, "old_fenn", locale);
            var step = session.StartAsync().GetAwaiter().GetResult();
            var line = step as DialogKit.Core.LineStep;
            t.Eq(line?.VoicePath, $"res://demo/voice/{locale}/dlg.fenn_main.greet.wav", $"fenn greeting voice ({locale})");
        }
    }
}
