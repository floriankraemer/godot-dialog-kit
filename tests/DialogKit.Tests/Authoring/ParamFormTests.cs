using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Authoring;

public class ParamFormBuilderTests
{
    private static FieldDescriptor F(ParamType t, bool required = true, params string[] choices) =>
        new("f", t, required, null, choices, "");

    [Fact]
    public void FieldsMirrorSchema()
    {
        var schema = ParamSchema.Of(
            new ParamSpec("quest", ParamType.QuestRef, "Quest id."),
            new ParamSpec("state", ParamType.Enum, "State", false) { Default = "active", Choices = new[] { "active", "failed" } });
        var fields = ParamFormBuilder.Fields(schema);
        Assert.Equal(2, fields.Count);
        Assert.Equal(new FieldDescriptor("quest", ParamType.QuestRef, true, null, System.Array.Empty<string>(), "Quest id."), fields[0], new FieldComparer());
        Assert.Equal("active", fields[1].Default);
        Assert.False(fields[1].Required);
        Assert.Equal(new[] { "active", "failed" }, fields[1].Choices);
    }

    private sealed class FieldComparer : System.Collections.Generic.IEqualityComparer<FieldDescriptor>
    {
        public bool Equals(FieldDescriptor? a, FieldDescriptor? b) =>
            a!.Name == b!.Name && a.Type == b.Type && a.Required == b.Required && Equals(a.Default, b.Default)
            && a.Choices.SequenceEqual(b.Choices) && a.Description == b.Description;
        public int GetHashCode(FieldDescriptor f) => f.Name.GetHashCode();
    }

    [Fact]
    public void ParsesStringsAndRefs()
    {
        Assert.Equal("abc", ParamFormBuilder.Parse(F(ParamType.String), "abc"));
        Assert.Equal("npc", ParamFormBuilder.Parse(F(ParamType.CharacterRef), "npc"));
    }

    [Fact]
    public void ParsesNumbersWithInvariantCulture()
    {
        Assert.Equal(1.5, ParamFormBuilder.Parse(F(ParamType.Number), "1.5"));
        Assert.Equal(-3d, ParamFormBuilder.Parse(F(ParamType.Number), " -3 "));
        Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(F(ParamType.Number), "1,5x"));
        Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(F(ParamType.Number), "abc"));
    }

    [Fact]
    public void ParsesIntegersAndRejectsFractions()
    {
        Assert.Equal(7d, ParamFormBuilder.Parse(F(ParamType.Integer), "7"));
        Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(F(ParamType.Integer), "7.5"));
    }

    [Fact]
    public void ParsesBools()
    {
        Assert.Equal(true, ParamFormBuilder.Parse(F(ParamType.Bool), "true"));
        Assert.Equal(false, ParamFormBuilder.Parse(F(ParamType.Bool), "False"));
        Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(F(ParamType.Bool), "maybe"));
    }

    [Fact]
    public void EnumMustBeAmongChoices()
    {
        var f = F(ParamType.Enum, true, "a", "b");
        Assert.Equal("a", ParamFormBuilder.Parse(f, "a"));
        var ex = Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(f, "c"));
        Assert.Contains("a, b", ex.Message);
    }

    [Fact]
    public void AnyParsesJsonIntoNormalizedValues()
    {
        var v = ParamFormBuilder.Parse(F(ParamType.Any), "{\"a\":1,\"b\":[true,\"x\",null],\"c\":{\"d\":2}}");
        var bag = Assert.IsType<ParamBag>(v);
        Assert.Equal(1d, bag["a"]);
        var list = Assert.IsType<System.Collections.Generic.IReadOnlyList<object?>>(bag["b"], exactMatch: false);
        Assert.Equal(new object?[] { true, "x", null }, list);
        Assert.Equal(2d, ((ParamBag)bag["c"]!)["d"]);
        Assert.Equal(3d, ParamFormBuilder.Parse(F(ParamType.Any), "3"));
        Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(F(ParamType.Any), "{oops"));
    }

    [Fact]
    public void EmptyInputRespectsRequired()
    {
        Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(F(ParamType.String), ""));
        Assert.Throws<DialogException>(() => ParamFormBuilder.Parse(F(ParamType.Number), " "));
        Assert.Null(ParamFormBuilder.Parse(F(ParamType.Number, false), ""));
        var withDefault = new FieldDescriptor("f", ParamType.Bool, false, true, System.Array.Empty<string>(), "");
        Assert.Equal(true, ParamFormBuilder.Parse(withDefault, ""));
    }

    [Fact]
    public void FormatRoundTrips()
    {
        Assert.Equal("", ParamFormBuilder.Format(F(ParamType.String), null));
        Assert.Equal("abc", ParamFormBuilder.Format(F(ParamType.String), "abc"));
        Assert.Equal("5", ParamFormBuilder.Format(F(ParamType.Integer), 5d));
        Assert.Equal("1.5", ParamFormBuilder.Format(F(ParamType.Number), 1.5));
        Assert.Equal("true", ParamFormBuilder.Format(F(ParamType.Bool), true));
        var any = ParamFormBuilder.Parse(F(ParamType.Any), "{\"a\":[1,2]}");
        var text = ParamFormBuilder.Format(F(ParamType.Any), any);
        Assert.Equal(any, ParamFormBuilder.Parse(F(ParamType.Any), text));
    }
}

public class ReferenceCatalogTests
{
    private static ReferenceCatalog Catalog()
    {
        var db = new DialogDatabase();
        db.AddOrReplace(new CharacterDef { Id = "npc" });
        db.AddOrReplace(new CharacterDef { Id = "guard" });
        db.AddOrReplace(new FactionDef { Id = "town" });
        db.AddOrReplace(AuthoringFixture.Sample());
        return new ReferenceCatalog(db, StandingTiers.Default);
    }

    [Fact]
    public void ListsContentIdsPerType()
    {
        var c = Catalog();
        Assert.Equal(new[] { "guard", "npc" }, c.Options(ParamType.CharacterRef, null));
        Assert.Equal(new[] { "town" }, c.Options(ParamType.FactionRef, null));
        Assert.Equal(new[] { "g1" }, c.Options(ParamType.DialogRef, null));
        Assert.Contains("friendly", c.Options(ParamType.TierRef, null));
    }

    [Fact]
    public void NodeRefUsesCurrentGraph()
    {
        var c = Catalog();
        Assert.Equal(new[] { "greet", "ask", "deal", "route", "bye" }, c.Options(ParamType.NodeRef, AuthoringFixture.Sample()));
        Assert.Empty(c.Options(ParamType.NodeRef, null));
    }

    [Theory]
    [InlineData(ParamType.String)]
    [InlineData(ParamType.QuestRef)]
    [InlineData(ParamType.VariableRef)]
    [InlineData(ParamType.Number)]
    [InlineData(ParamType.Any)]
    public void OtherTypesAreEmpty(ParamType type) => Assert.Empty(Catalog().Options(type, null));
}

public class ParamSchemaJsonTests
{
    [Fact]
    public void ProducesObjectSchemaWithPropertiesAndRequired()
    {
        var schema = ParamSchema.Of(
            new ParamSpec("quest", ParamType.QuestRef, "Quest id."),
            new ParamSpec("state", ParamType.Enum, "State", false) { Default = "active", Choices = new[] { "active", "failed" } },
            new ParamSpec("n", ParamType.Integer),
            new ParamSpec("x", ParamType.Number, "", false),
            new ParamSpec("on", ParamType.Bool, "", false),
            new ParamSpec("any", ParamType.Any, "", false));
        JsonObject json = ParamSchemaJson.ToJsonSchema(schema);

        Assert.Equal("object", (string?)json["type"]);
        var props = json["properties"]!.AsObject();
        Assert.Equal("string", (string?)props["quest"]!["type"]);
        Assert.Equal("Quest id.", (string?)props["quest"]!["description"]);
        Assert.Equal("string", (string?)props["state"]!["type"]);
        Assert.Equal(new[] { "active", "failed" }, props["state"]!["enum"]!.AsArray().Select(n => (string?)n));
        Assert.Equal("active", (string?)props["state"]!["default"]);
        Assert.Equal("integer", (string?)props["n"]!["type"]);
        Assert.Equal("number", (string?)props["x"]!["type"]);
        Assert.Equal("boolean", (string?)props["on"]!["type"]);
        Assert.Null(props["any"]!["type"]);
        Assert.Equal(new[] { "quest", "n" }, json["required"]!.AsArray().Select(n => (string?)n));
    }

    [Fact]
    public void EmptySchemaHasNoRequiredList()
    {
        var json = ParamSchemaJson.ToJsonSchema(ParamSchema.Empty);
        Assert.Equal("object", (string?)json["type"]);
        Assert.Empty(json["properties"]!.AsObject());
        Assert.Null(json["required"]);
    }
}
