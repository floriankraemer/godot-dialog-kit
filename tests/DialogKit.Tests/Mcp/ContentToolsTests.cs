using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class ContentToolsTests
{
    [Fact]
    public void ListContentReturnsEverything()
    {
        var data = McpKit.Ok(McpKit.Host(), "dialog_list_content");
        Assert.Equal("npc", (string)data["characters"]![0]!["id"]!);
        Assert.Equal("Npc", (string)data["characters"]![0]!["name"]!);
        Assert.Equal("town", (string)data["factions"]![0]!["id"]!);
        Assert.Equal("g1", (string)data["dialogs"]![0]!["id"]!);
        Assert.Equal(5, (int)data["dialogs"]![0]!["node_count"]!);
    }

    [Theory]
    [InlineData("character", "characters")]
    [InlineData("faction", "factions")]
    [InlineData("dialog", "dialogs")]
    public void ListContentFiltersByKind(string kind, string key)
    {
        var data = McpKit.Ok(McpKit.Host(), "dialog_list_content", $"{{\"kind\":\"{kind}\"}}");
        Assert.Equal(new[] { key }, data.Select(kv => kv.Key).Where(k => k != "problems"));
    }

    [Fact]
    public void ListContentRejectsUnknownKindAndReportsBrokenFiles()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Graph, "broken", "{");
        var host = McpKit.Host(ws);
        Assert.Contains("kind", McpKit.Fail(host, "dialog_list_content", "{\"kind\":\"weapon\"}"));
        Assert.NotEmpty((JsonArray)McpKit.Ok(host, "dialog_list_content")["problems"]!);
    }

    [Fact]
    public void GetReturnsStoredJson()
    {
        var host = McpKit.Host();
        Assert.Equal("npc", (string)McpKit.Ok(host, "dialog_get_character", "{\"id\":\"npc\"}")["id"]!);
        Assert.Equal("town", (string)McpKit.Ok(host, "dialog_get_faction", "{\"id\":\"town\"}")["id"]!);
        Assert.Equal("greet", (string)McpKit.Ok(host, "dialog_get_dialog", "{\"id\":\"g1\"}")["entry"]!);
    }

    [Fact]
    public void GetMissingOrInvalidIdFails()
    {
        var host = McpKit.Host();
        Assert.Contains("nobody", McpKit.Fail(host, "dialog_get_character", "{\"id\":\"nobody\"}"));
        Assert.Contains("valid id", McpKit.Fail(host, "dialog_get_dialog", "{\"id\":\"../x\"}"));
    }

    [Fact]
    public void UpsertCharacterCreatesThenUpdates()
    {
        var ws = McpKit.Workspace();
        var host = McpKit.Host(ws);
        var first = McpKit.Ok(host, "dialog_upsert_character", "{\"character\":{\"id\":\"smith\",\"name\":\"Smith\",\"faction\":\"town\"}}");
        Assert.True((bool)first["created"]!);
        Assert.Equal("smith", McpKit.Serializer.ReadCharacter(ws.Read(ContentKind.Character, "smith")!).Id);
        var second = McpKit.Ok(host, "dialog_upsert_character", "{\"character\":{\"id\":\"smith\",\"name\":\"Smith II\"}}");
        Assert.False((bool)second["created"]!);
        Assert.Equal("Smith II", McpKit.Serializer.ReadCharacter(ws.Read(ContentKind.Character, "smith")!).Name.Fallback);
    }

    [Fact]
    public void UpsertAcceptsStringifiedJson()
    {
        var ws = McpKit.Workspace();
        McpKit.Ok(McpKit.Host(ws), "dialog_upsert_faction", "{\"faction\":\"{\\\"id\\\":\\\"guild\\\"}\"}");
        Assert.NotNull(ws.Read(ContentKind.Faction, "guild"));
    }

    [Fact]
    public void UpsertFactionWritesFile()
    {
        var ws = McpKit.Workspace();
        McpKit.Ok(McpKit.Host(ws), "dialog_upsert_faction", "{\"faction\":{\"id\":\"guild\",\"relations\":{\"town\":0.5}}}");
        Assert.Equal(0.5, McpKit.Serializer.ReadFaction(ws.Read(ContentKind.Faction, "guild")!).Relations["town"]);
    }

    [Fact]
    public void UpsertRejectsInvalidContentWithoutWriting()
    {
        var ws = McpKit.Workspace();
        var host = McpKit.Host(ws);
        Assert.Contains("id", McpKit.Fail(host, "dialog_upsert_character", "{\"character\":{\"name\":\"x\"}}"));
        Assert.Contains("valid id", McpKit.Fail(host, "dialog_upsert_character", "{\"character\":{\"id\":\"../evil\"}}"));
        Assert.Contains("nodes", McpKit.Fail(host, "dialog_upsert_dialog", "{\"dialog\":{\"id\":\"d\",\"entry\":\"a\",\"nodes\":[{\"id\":\"a\",\"type\":\"bogus\"}]}}"));
        Assert.Null(ws.Read(ContentKind.Graph, "d"));
        Assert.Single(ws.List(ContentKind.Character));
    }

    [Fact]
    public void UpsertDialogWithValidationErrorsWritesNothingAndReportsIssues()
    {
        var ws = McpKit.Workspace();
        var msg = McpKit.Fail(McpKit.Host(ws), "dialog_upsert_dialog",
            "{\"dialog\":{\"id\":\"d\",\"entry\":\"a\",\"nodes\":[{\"id\":\"a\",\"type\":\"line\",\"text\":\"Hi\",\"next\":\"ghost\"}]}}");
        Assert.Contains("dangling_target", msg);
        Assert.Contains("nothing was written", msg);
        Assert.Null(ws.Read(ContentKind.Graph, "d"));
    }

    [Fact]
    public void UpsertDialogWithOnlyWarningsWritesAndReturnsThem()
    {
        var ws = McpKit.Workspace();
        var data = McpKit.Ok(McpKit.Host(ws), "dialog_upsert_dialog",
            "{\"dialog\":{\"id\":\"d\",\"entry\":\"a\",\"nodes\":[{\"id\":\"a\",\"type\":\"end\"},{\"id\":\"lost\",\"type\":\"end\"}]}}");
        Assert.True((int)data["issue_count"]! >= 1);
        Assert.NotNull(ws.Read(ContentKind.Graph, "d"));
    }

    [Fact]
    public void UpsertAndDeleteRefuseWhenEditorHasUnsavedChanges_ButWriteWhenClean()
    {
        var ws = McpKit.Workspace();
        var editor = new FakeEditorSurface();
        var live = new DialogKit.Authoring.GraphEditor(McpKit.ReadGraph(ws, "g1"));
        editor.Open_["g1"] = live;
        var host = McpKit.Host(ws, editor);
        var json = McpKit.Serializer.Write(McpKit.ReadGraph(ws, "g1"));

        McpKit.Ok(host, "dialog_upsert_dialog", "{\"dialog\":" + json + "}"); // clean: allowed
        Assert.Contains("g1", editor.Refreshed);

        live.AddNode("end", "extra"); // now dirty
        Assert.Contains("unsaved changes", McpKit.Fail(host, "dialog_upsert_dialog", "{\"dialog\":" + json + "}"));
        Assert.Contains("unsaved changes", McpKit.Fail(host, "dialog_delete_content", "{\"kind\":\"dialog\",\"id\":\"g1\"}"));
        Assert.NotNull(ws.Read(ContentKind.Graph, "g1"));
    }

    [Fact]
    public void UpsertDialogRefreshesAnOpenEditor()
    {
        var editor = new FakeEditorSurface();
        var ws = McpKit.Workspace();
        McpKit.Ok(McpKit.Host(ws, editor), "dialog_upsert_dialog", "{\"dialog\":{\"id\":\"d\",\"entry\":\"a\",\"nodes\":[{\"id\":\"a\",\"type\":\"end\"}]}}");
        Assert.Contains("d", editor.Refreshed);
    }

    [Fact]
    public void DeleteContentRemovesOrFails()
    {
        var ws = McpKit.Workspace();
        var host = McpKit.Host(ws);
        McpKit.Ok(host, "dialog_delete_content", "{\"kind\":\"faction\",\"id\":\"town\"}");
        Assert.Null(ws.Read(ContentKind.Faction, "town"));
        Assert.Contains("town", McpKit.Fail(host, "dialog_delete_content", "{\"kind\":\"faction\",\"id\":\"town\"}"));
        Assert.Contains("kind", McpKit.Fail(host, "dialog_delete_content", "{\"kind\":\"x\",\"id\":\"town\"}"));
    }
}
