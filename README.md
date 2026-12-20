# DialogKit

[![CI](https://github.com/floriankraemer/godot-dialog-kit/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/floriankraemer/godot-dialog-kit/actions/workflows/ci.yml)
[![Tests](https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/floriankraemer/godot-dialog-kit/badges/tests.json)](https://github.com/floriankraemer/godot-dialog-kit/actions/workflows/ci.yml)
[![Coverage](https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/floriankraemer/godot-dialog-kit/badges/coverage.json)](https://github.com/floriankraemer/godot-dialog-kit/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/floriankraemer/godot-dialog-kit/graph/badge.svg)](https://codecov.io/gh/floriankraemer/godot-dialog-kit)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=floriankraemer_godot-dialog-kit&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=floriankraemer_godot-dialog-kit)
[![Maintainability](https://sonarcloud.io/api/project_badges/measure?project=floriankraemer_godot-dialog-kit&metric=sqale_rating)](https://sonarcloud.io/summary/new_code?id=floriankraemer_godot-dialog-kit)
[![Reliability](https://sonarcloud.io/api/project_badges/measure?project=floriankraemer_godot-dialog-kit&metric=reliability_rating)](https://sonarcloud.io/summary/new_code?id=floriankraemer_godot-dialog-kit)
[![Security](https://sonarcloud.io/api/project_badges/measure?project=floriankraemer_godot-dialog-kit&metric=security_rating)](https://sonarcloud.io/summary/new_code?id=floriankraemer_godot-dialog-kit)
[![CodeQL](https://github.com/floriankraemer/godot-dialog-kit/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/floriankraemer/godot-dialog-kit/actions/workflows/codeql.yml)
[![License](https://img.shields.io/github/license/floriankraemer/godot-dialog-kit)](LICENSE)

DialogKit is an NPC dialog toolkit for Godot 4.8, written in C#. It does not assume a particular game. Quests, inventory and other game systems stay in your game and connect to the toolkit through small interfaces.

## What it does

- Branching dialog graphs: line, choice, branch, action, jump, AI line, end and custom nodes. Content is plain JSON that diffs well.
- Conditions and effects as plug-in handlers. Ten conditions and seven effects are built in; your game adds more through `IDialogExtension`.
- Standing per character and per faction, combined by a policy and grouped into tiers. Faction changes spill over to allied and rival factions.
- Quest-aware options through `IQuestService`. The toolkit never stores quest data.
- Events on a bus that your game systems subscribe to, a host-authoritative model for multiplayer, and save/load of dialog state and open sessions (explicit: nothing is saved automatically, see [docs/saving.md](docs/saving.md)).
- Localization with stable keys, CSV export in Godot's translation format, a missing-translation check, and built-in English and German texts for the toolkit's own strings.
- Voice lines: audio files found by convention per locale (or set per node), played by `DialogRunner` through an audio player, and `Refresh()` to re-evaluate the open step after the game world changed.
- Optional AI: character personas, AI-generated lines with an authored fallback, and live role-play that can only trigger outcomes the authors wrote. Providers: Anthropic API, Ollama, offline mock.
- A "Dialog" tab in the Godot editor with a graph editor, inspector forms, validator and preview.
- An MCP server so an AI client can author, validate and play-test dialogs.

## Quick start

Copy `addons/dialogkit` into your project, build the C# solution, enable the plugin and put dialog JSON under `res://dialog/`.

DialogKit does not save dialog state on its own: standing, quests, variables and visit history live in memory and are lost when the game closes. Call `DialogSaveFile.Save` and `Load`, see [docs/saving.md](docs/saving.md). The quick start code, the architecture and the guides are in [docs/README.md](docs/README.md).

## Demo

The project root is itself a working integration. Open it in Godot 4.8 with C# support:

```
Godot_v4.8 --path .
```

The main scene is `demo/demo.tscn` (`demo/DemoMain.cs`, `demo/scripts/`). Pick a character, talk, and watch standing, the quest and the event log change on the right. The language button switches between English and German. In this repository the project setting `dialogkit/content_root` points at `res://demo/content`, so the editor tab "Dialog" shows the demo content. In your own project the default is `res://dialog`; change it in the content browser of the tab.

![The demo scene: Mara greets the player, with standing, quest state and event log on the right.](docs/images/demo-line.png)

![Mara offers choices; one is disabled until the player has standing with the guild.](docs/images/demo-choice.png)

## Editor

The plugin adds a "Dialog" tab next to 2D, 3D and Script: content browser, graph view and an inspector with node, graph, character, validate and preview tabs. More in [docs/editor.md](docs/editor.md).

![The Dialog tab with the demo dialog mara_main open and its first node selected.](docs/images/editor-graph.png)

![The Preview tab plays the open dialog with a typed player context; the current node is highlighted in the graph.](docs/images/editor-preview.png)

## Tests

Pure C# layers, with xUnit:

```
dotnet test tests/DialogKit.Tests
```

Godot code, with the headless runner (build the C# project first):

```
dotnet build DialogKit.csproj
Godot_v4.8_console --headless --path . res://tests/godot/run_tests.tscn
```

Look for `N checks, 0 failures` at the end. After adding new `[GlobalClass]` scripts or scenes, run `Godot_v4.8_console --headless --editor --quit` once to refresh the class cache.

## MCP

Set up the stdio server in your AI client's `.mcp.json`:

```json
{
  "mcpServers": {
    "dialogkit": {
      "command": "dotnet",
      "args": ["run", "--project", "mcp-server/DialogKit.Mcp"],
      "env": { "DIALOGKIT_CONTENT_DIR": "demo/content" }
    }
  }
}
```

Tools, editor and runtime bridges and security notes are in [docs/mcp.md](docs/mcp.md).

## Documentation

All documents are in [docs/](docs/README.md): architecture, data format, extending, integration, AI, localization, editor and MCP.

## License

MIT. See [LICENSE](LICENSE).
