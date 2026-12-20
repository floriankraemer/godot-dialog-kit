using System;
using DialogKit.Ai;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Ai;

public class PersonaPromptBuilderTests
{
    private const string Rules =
        "# Output rules\n" +
        "- Stay in character at all times.\n" +
        "- Reply with exactly one short spoken line.\n" +
        "- No stage directions, no narration, no actions in asterisks or brackets.\n" +
        "- No markdown or other formatting.\n" +
        "- Never mention being an AI, a language model or a game.";

    [Fact]
    public void MinimalInputOmitsEmptySections()
    {
        var input = new PromptInput("Bob", Persona.Empty, null, 0, "", "", Array.Empty<QuestContext>(), "en", null);
        var expected =
            "# Character\nYou are Bob.\n\n" +
            "# Language\nReply in English (locale \"en\").\n\n" +
            Rules;
        Assert.Equal(expected, new PersonaPromptBuilder().BuildSystemPrompt(input));
    }

    [Fact]
    public void FullInputSnapshot()
    {
        var persona = new Persona
        {
            Description = "A gruff innkeeper.",
            Personality = "Suspicious but kind.",
            SpeechStyle = "Short sentences.",
            Knowledge = "Knows every traveller.",
            Goals = "Keep the inn full.",
            Secrets = "Hides stolen goods.",
            Boundaries = "Never talks about the war.",
            ExampleLines = new[] { "Ale's cold.", "Pay first." },
        };
        var input = new PromptInput("Anna", persona, "Guild", 12.5, "friendly", "Friendly",
            new[] { new QuestContext("q1", QuestState.Active), new QuestContext("q2", QuestState.Completed) }, "de", "Keep it under 20 words.");

        var expected =
            "# Character\nYou are Anna.\nFaction: Guild\nA gruff innkeeper.\n\n" +
            "# Personality\nSuspicious but kind.\n\n" +
            "# Speech style\nShort sentences.\nExample lines:\n- Ale's cold.\n- Pay first.\n\n" +
            "# Knowledge\nKnows every traveller.\n\n" +
            "# Goals\nKeep the inn full.\n\n" +
            "# Secrets (never reveal directly)\nHides stolen goods.\n\n" +
            "# Boundaries\nNever talks about the war.\n\n" +
            "# Relationship to the player\nThe player's standing with you is Friendly (12.5). Let this shape your attitude.\n\n" +
            "# Quest context\n- q1: Active\n- q2: Completed\n\n" +
            "# Language\nReply in German (locale \"de\").\n\n" +
            Rules + "\n\n" +
            "# Additional instructions\nKeep it under 20 words.";
        Assert.Equal(expected, new PersonaPromptBuilder().BuildSystemPrompt(input));
    }

    [Fact]
    public void UnknownLocaleUsesCodeAndOutputIsDeterministic()
    {
        var input = new PromptInput("Bob", Persona.Empty, null, 0, "", "", Array.Empty<QuestContext>(), "xx-YY", null);
        var b = new PersonaPromptBuilder();
        Assert.Contains("Reply in the language with locale code \"xx-YY\".", b.BuildSystemPrompt(input));
        Assert.Equal(b.BuildSystemPrompt(input), b.BuildSystemPrompt(input));
    }
}
