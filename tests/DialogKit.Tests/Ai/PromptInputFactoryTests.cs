using System;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.Tests.Ai.Fakes;
using Xunit;

namespace DialogKit.Tests.Ai;

public class PromptInputFactoryTests
{
    [Fact]
    public void ResolvesNamesStandingAndQuests()
    {
        var w = new AiTestWorld();
        w.Content.FactionMap["guild"] = new FactionDef { Id = "guild", Name = new LocalizedText("f.guild", "Guild") };
        w.Standing.Effective = 12.5;
        w.Quests.States["q1"] = QuestState.Active;
        w.Localizer.Table["de:c.anna"] = "Anna die Wirtin";
        w.Localizer.Table["de:tier.friendly"] = "Freundlich";
        var persona = new Persona { Description = "An innkeeper." };
        var ch = new CharacterDef { Id = "anna", Name = new LocalizedText("c.anna", "Anna"), FactionId = "guild", Persona = persona };
        var ctx = w.Context(ch, locale: "de");

        var input = PromptInputFactory.From(ctx, new[] { "q1", "q2" });

        Assert.Equal("Anna die Wirtin", input.CharacterName);
        Assert.Same(persona, input.Persona);
        Assert.Equal("Guild", input.FactionName);
        Assert.Equal(12.5, input.StandingValue);
        Assert.Equal("friendly", input.StandingTierId);
        Assert.Equal("Freundlich", input.StandingTierName);
        Assert.Equal("de", input.Locale);
        Assert.Equal(new[] { new QuestContext("q1", QuestState.Active), new QuestContext("q2", QuestState.NotStarted) }, input.Quests);
    }

    [Fact]
    public void CharacterWithoutFactionHasNullFaction()
    {
        var w = new AiTestWorld();
        var ch = new CharacterDef { Id = "bob", Name = new LocalizedText("", "Bob") };
        var input = PromptInputFactory.From(w.Context(ch), Array.Empty<string>());
        Assert.Null(input.FactionName);
        Assert.Equal("Bob", input.CharacterName);
    }

    [Fact]
    public void MissingCharacterFallsBackToGenericName()
    {
        var w = new AiTestWorld();
        var input = PromptInputFactory.From(w.Context(null), Array.Empty<string>());
        Assert.Equal("the character", input.CharacterName);
        Assert.True(input.Persona.IsEmpty);
    }
}
