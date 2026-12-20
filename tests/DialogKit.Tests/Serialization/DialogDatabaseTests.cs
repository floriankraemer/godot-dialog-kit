using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Serialization;

public class DialogDatabaseTests : System.IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dialogkit_" + System.Guid.NewGuid().ToString("N"));
    private readonly DialogJsonSerializer _s = new();

    public DialogDatabaseTests() => Directory.CreateDirectory(_dir);
    public void Dispose()
    {
        Directory.Delete(_dir, true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Database_stores_replaces_and_removes()
    {
        var db = new DialogDatabase();
        db.AddOrReplace(Samples.FullCharacter());
        db.AddOrReplace(Samples.FullFaction());
        db.AddOrReplace(Samples.FullGraph());
        Assert.NotNull(db.GetCharacter("merchant"));
        Assert.NotNull(db.GetFaction("guild"));
        Assert.NotNull(db.GetGraph("merchant_intro"));
        Assert.Null(db.GetCharacter("nobody"));

        db.AddOrReplace(Samples.FullCharacter() with { Tags = new[] { "new" } });
        Assert.Single(db.Characters);
        Assert.Equal("new", db.GetCharacter("merchant")!.Tags[0]);

        Assert.True(db.RemoveCharacter("merchant"));
        Assert.False(db.RemoveCharacter("merchant"));
        Assert.True(db.RemoveFaction("guild"));
        Assert.True(db.RemoveGraph("merchant_intro"));
        Assert.Empty(db.Graphs);
    }

    [Fact]
    public void Content_file_names_follow_convention()
    {
        Assert.Equal("merchant.character.json", ContentFileNames.For(ContentKind.Character, "merchant"));
        Assert.Equal("guild.faction.json", ContentFileNames.For(ContentKind.Faction, "guild"));
        Assert.Equal("intro.dialog.json", ContentFileNames.For(ContentKind.Graph, "intro"));
    }

    [Fact]
    public void File_system_source_reads_recursively_and_loader_fills_database()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sub", "deep"));
        File.WriteAllText(Path.Combine(_dir, "merchant.character.json"), _s.Write(Samples.FullCharacter()));
        File.WriteAllText(Path.Combine(_dir, "sub", "guild.faction.json"), _s.Write(Samples.FullFaction()));
        File.WriteAllText(Path.Combine(_dir, "sub", "deep", "merchant_intro.dialog.json"), _s.Write(Samples.FullGraph()));
        File.WriteAllText(Path.Combine(_dir, "readme.txt"), "ignore me");

        var files = new FileSystemContentSource(_dir).ReadAll().ToList();
        Assert.Equal(3, files.Count);

        var result = DialogContentLoader.Load(new FileSystemContentSource(_dir), _s);
        Assert.Empty(result.Issues);
        Assert.NotNull(result.Database.GetCharacter("merchant"));
        Assert.NotNull(result.Database.GetFaction("guild"));
        Assert.NotNull(result.Database.GetGraph("merchant_intro"));
    }

    [Fact]
    public void Missing_root_yields_no_files()
    {
        Assert.Empty(new FileSystemContentSource(Path.Combine(_dir, "nope")).ReadAll());
    }

    private sealed class ListSource : IContentSource
    {
        private readonly List<ContentFile> _files;
        public ListSource(params ContentFile[] files) => _files = files.ToList();
        public IEnumerable<ContentFile> ReadAll() => _files;
    }

    [Fact]
    public void Parse_errors_become_issues_and_loading_continues()
    {
        var src = new ListSource(
            new ContentFile("bad.dialog.json", "{ not json"),
            new ContentFile("old.faction.json", """{"format":7,"id":"old"}"""),
            new ContentFile("merchant.character.json", _s.Write(Samples.FullCharacter())));
        var result = DialogContentLoader.Load(src, _s);
        Assert.Equal(2, result.Issues.Count);
        Assert.All(result.Issues, i =>
        {
            Assert.Equal(IssueSeverity.Error, i.Severity);
            Assert.Equal("parse_error", i.Code);
        });
        Assert.Contains("bad.dialog.json", result.Issues[0].Message);
        Assert.Contains("old.faction.json", result.Issues[1].Message);
        Assert.NotNull(result.Database.GetCharacter("merchant"));
    }

    [Fact]
    public void Duplicate_ids_are_reported_and_first_wins()
    {
        var first = _s.Write(Samples.FullCharacter());
        var second = _s.Write(Samples.FullCharacter() with { Tags = new[] { "other" } });
        var result = DialogContentLoader.Load(new ListSource(new ContentFile("a/merchant.character.json", first), new ContentFile("b/merchant.character.json", second)), _s);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("duplicate_id", issue.Code);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal("merchant", issue.CharacterId);
        Assert.Contains("b/merchant.character.json", issue.Message);
        Assert.Equal("trader", result.Database.GetCharacter("merchant")!.Tags[0]);
    }
}

public class ContentLoaderIdAndSizeTests : System.IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dialogkit_" + System.Guid.NewGuid().ToString("N"));
    private readonly DialogJsonSerializer _s = new();

    public ContentLoaderIdAndSizeTests() => Directory.CreateDirectory(_dir);
    public void Dispose()
    {
        Directory.Delete(_dir, true);
        GC.SuppressFinalize(this);
    }

    private sealed class ListSource : IContentSource
    {
        private readonly ContentFile[] _files;
        public ListSource(params ContentFile[] files) => _files = files;
        public IEnumerable<ContentFile> ReadAll() => _files;
    }

    [Fact]
    public void File_id_must_match_json_id_and_file_is_skipped()
    {
        var json = _s.Write(Samples.FullCharacter()); // id "merchant"
        var result = DialogContentLoader.Load(new ListSource(new ContentFile("foo.character.json", json)), _s);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("id_mismatch", issue.Code);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Contains("foo.character.json", issue.Message);
        Assert.Contains("'foo'", issue.Message);
        Assert.Contains("'merchant'", issue.Message);
        Assert.Null(result.Database.GetCharacter("merchant"));
    }

    [Fact]
    public void Oversize_file_is_reported_not_read()
    {
        File.WriteAllText(Path.Combine(_dir, "big.character.json"), new string(' ', (int)ContentFileNames.MaxFileBytes + 1));
        var result = DialogContentLoader.Load(new FileSystemContentSource(_dir), _s);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("parse_error", issue.Code);
        Assert.Contains("big.character.json", issue.Message);
        Assert.Contains("larger than 4 MiB", issue.Message);
    }
}
