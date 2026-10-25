using OpenEngine.Core.Localization;
using Xunit;

namespace OpenEngine.Core.Tests;

public class StringTableTests
{
    private const int English = 0;
    private const int Russian = 1;

    [Fact]
    public void Switching_the_locale_switches_the_strings()
    {
        var table = new StringTable(English);
        table.Add(English, Keys.Score, "Score: {0}");
        table.Add(Russian, Keys.Score, "Счёт: {0}");

        table.Locale = Russian;
        Assert.Equal("Счёт: {0}", table.Get(Keys.Score));
        table.Locale = English;
        Assert.Equal("Score: {0}", table.Get(Keys.Score));
    }

    [Fact]
    public void A_missing_translation_falls_back_to_the_default_locale()
    {
        var table = new StringTable(English);
        table.Add(English, Keys.Score, "Score");
        table.Locale = Russian;

        Assert.Equal("Score", table.Get(Keys.Score));
    }

    [Fact]
    public void A_key_missing_everywhere_reports_the_key_itself()
    {
        var table = new StringTable(English);

        Assert.Equal(Keys.Score.ToString(), table.Get(Keys.Score));
        Assert.Equal(Keys.Score.ToString(), table.Get(Keys.Score));
    }

    [Fact]
    public void Formatting_substitutes_arguments()
    {
        var table = new StringTable(English);
        table.Add(English, Keys.Score, "Score: {0} of {1}");

        Assert.Equal("Score: 3 of 9", table.Get(Keys.Score, 3, 9));
    }

    [Fact]
    public void Adding_over_an_entry_replaces_it()
    {
        var table = new StringTable(English);
        table.Add(English, Keys.Score, "Points");
        table.Add(English, Keys.Score, "Score");

        Assert.Equal("Score", table.Get(Keys.Score));
    }

    [Fact]
    public void Reading_in_the_active_locale_allocates_nothing()
    {
        var table = new StringTable(English);
        table.Add(English, Keys.Score, "Score: {0}");
        table.Add(Russian, Keys.Score, "Счёт: {0}");
        table.Locale = Russian;
        _ = table.Get(Keys.Score);
        _ = table.Get(Keys.Missing); // prime the cached key text

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            Assert.Equal("Счёт: {0}", table.Get(Keys.Score));
            _ = table.Get(Keys.Missing);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    /// <summary>Sample keys, as a game would declare them in an enum.</summary>
    private static class Keys
    {
        public const int Score = 1;
        public const int Missing = 2;
    }
}
