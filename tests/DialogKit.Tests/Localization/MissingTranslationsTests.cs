using System;
using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.Localization;
using Xunit;

namespace DialogKit.Tests.Localization;

public class MissingTranslationsTests
{
    private static InMemoryLocalizer Localizer() => new(new LocalizationTable(
        new[] { "de" },
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["de"] = new Dictionary<string, string> { ["k1"] = "Eins" },
        }));

    [Fact]
    public void ListsLocaleKeyPairsWithoutTranslation()
    {
        var entries = new[]
        {
            new LocalizationEntry("k1", "One", "ctx"),
            new LocalizationEntry("k2", "Two", "ctx"),
        };

        var missing = MissingTranslations.Find(entries, Localizer(), new[] { "de", "fr" });

        Assert.Equal(new[] { ("de", "k2"), ("fr", "k1"), ("fr", "k2") }, missing);
    }

    [Fact]
    public void DeduplicatesEntriesByKey()
    {
        var entries = new[]
        {
            new LocalizationEntry("k2", "Two", "a"),
            new LocalizationEntry("k2", "Two", "b"),
        };

        var missing = MissingTranslations.Find(entries, Localizer(), new[] { "de" });

        Assert.Equal(new[] { ("de", "k2") }, missing);
    }

    [Fact]
    public void NothingMissingWhenAllKeysTranslated()
    {
        var entries = new[] { new LocalizationEntry("k1", "One", "ctx") };

        Assert.Empty(MissingTranslations.Find(entries, Localizer(), new[] { "de" }));
    }

    [Fact]
    public void NoLocalesMeansNothingMissing()
    {
        var entries = new[] { new LocalizationEntry("k2", "Two", "ctx") };

        Assert.Empty(MissingTranslations.Find(entries, Localizer(), Array.Empty<string>()));
    }
}
