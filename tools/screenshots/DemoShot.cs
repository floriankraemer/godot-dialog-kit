using System.Linq;
using DemoGame;
using Godot;

namespace DialogKit.Tools;

/// <summary>
/// Debug tool (not used by the game): instances the demo, starts the first character's dialog, saves a screenshot, plays the
/// first enabled choice, saves a second one and quits. Run: <c>godot --path . res://tools/screenshots/demo_shot.tscn -- --shot=out.png</c>
/// (the second file is named <c>out-choice.png</c>).
/// </summary>
public partial class DemoShot : Node
{
    public override async void _Ready()
    {
        var path = OS.GetCmdlineUserArgs().Select(a => a.Split('=', 2)).Where(p => p[0] == "--shot" && p.Length == 2).Select(p => p[1]).FirstOrDefault();
        if (string.IsNullOrEmpty(path))
        {
            GD.PushError("Pass --shot=<png path> after --.");
            GetTree().Quit(1);
            return;
        }
        GetWindow().Size = new Vector2I(1280, 720);
        var demo = GD.Load<PackedScene>("res://demo/demo.tscn").Instantiate<DemoMain>();
        AddChild(demo);
        await Frames(5);
        demo.StartTalk(DemoGame.GameHost.CharacterIds[0]);
        await Frames(10);
        Save(path);
        // Advance until a choice is shown, then pick the first enabled one.
        for (var i = 0; i < 6 && demo.ChoicesBox.GetChildCount() == 0; i++)
        {
            if (demo.ContinueButton.Visible) demo.Runner.Advance();
            await Frames(5);
        }
        await Frames(5);
        Save(System.IO.Path.ChangeExtension(path, null) + "-choice.png");
        var pick = demo.ChoicesBox.GetChildren().OfType<Button>().FirstOrDefault(b => !b.Disabled);
        pick?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(10);
        Save(System.IO.Path.ChangeExtension(path, null) + "-after.png");
        GetTree().Quit();
    }

    private async System.Threading.Tasks.Task Frames(int n)
    {
        for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private void Save(string path)
    {
        var error = GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"DialogKit screenshot {path}: {error}");
    }
}
