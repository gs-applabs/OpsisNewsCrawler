using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class PersistenceRecoveryTests
{
    [Fact]
    public void NullHistoryRowsDoNotDiscardValidPrices()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "quotes.json");
            File.WriteAllText(path, """{"BROKEN":null,"X":{"20261125":10,"20261126":12}}""");
            File.WriteAllText(Path.Combine(dir, "quotes-ohlc.json"), """{"BROKEN":null,"X":{"20261125":null,"20261126":[10,12,10,12,1]}}""");
            File.WriteAllText(Path.Combine(dir, "quotes-backfill.json"), """{"BROKEN":null,"X":"20261126"}""");
            var store = new QuoteStore(path);
            Assert.Equal(new[] { 10m, 12m }, store.History("X"));
            Assert.Equal(2, store.Candles("X").Count);
            Assert.Null(store.BackfillDay("BROKEN"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ReadLaterAndFeedbackTolerateNullFields()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var later = Path.Combine(dir, "later.json");
            File.WriteAllText(later, """[null,{"Title":null,"Url":"https://example.org/a","Source":null,"SavedAt":"2026-11-26T00:00:00Z"},{"Url":null}]""");
            var store = new ReadLaterStore(later);
            Assert.Equal("", Assert.Single(store.Items).Title);
            var file = Path.Combine(dir, "breaking.json");
            File.WriteAllText(file, """{"MutedSources":null,"MutedTopics":[null,"topic"],"RejectedStories":null,"SourceRejections":{"X":2147483647,"x":-1}}""");
            var feedback = BreakingFeedback.Load(file);
            Assert.Empty(feedback.MutedSources);
            Assert.Single(feedback.MutedTopics);
            Assert.Equal(-BreakingFeedback.MaxDelta, feedback.SourceDelta("x"));
            feedback.Save(file);
            Assert.Equal(-BreakingFeedback.MaxDelta, BreakingFeedback.Load(file).SourceDelta("X"));
            Assert.False(File.Exists(file + ".tmp"));
        }
        finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void RecoveryPreservesPreviousBadCopiesAndMalformedOriginal()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "later.json");
            File.WriteAllText(path + ".bad", "first damaged copy");
            File.WriteAllText(path, "second damaged copy");
            Assert.Empty(new ReadLaterStore(path).Items);
            Assert.Equal("first damaged copy", File.ReadAllText(path + ".bad"));
            Assert.Contains(Directory.GetFiles(dir), f => f.StartsWith(path + ".bad.") && File.ReadAllText(f) == "second damaged copy");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void InvalidTypedSettingsCannotBecomeDefaultsDuringImport()
    {
        var path = Path.GetTempFileName();
        try
        {
            const string damaged = """{"NewsRefreshSeconds":"not a number"}""";
            File.WriteAllText(path, damaged);
            Assert.Throws<System.Text.Json.JsonException>(() => AppConfig.ReadForImport(path));
            Assert.Equal(damaged, File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MalformedArchiveIsNotOverwrittenByNewStoriesUntilExplicitClear()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "archive.json");
            const string damaged = "{ broken";
            File.WriteAllText(path, damaged);
            var archive = new NewsArchive(path);
            var now = DateTimeOffset.UtcNow;
            archive.Observe(new[] { new NewsItem("Headline", "https://example.org/a", "Example", now) }, now);
            archive.Flush(now);
            Assert.Equal(damaged, File.ReadAllText(path));
            archive.Clear();
            archive.Observe(new[] { new NewsItem("New headline", "https://example.org/b", "Example", now) }, now);
            archive.Flush(now);
            Assert.Single(new NewsArchive(path).Search(new NewsQuery()));
        }
        finally { Directory.Delete(dir, true); }
    }

}
