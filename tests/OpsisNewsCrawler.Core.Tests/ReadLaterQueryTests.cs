using OpsisNewsCrawler.Core;
using Xunit;
namespace OpsisNewsCrawler.Core.Tests;
public class ReadLaterQueryTests
{
    static SavedArticle A(string title,string source,int day,string url="https://example.org/") =>
        new(title,url,source,new DateTimeOffset(2026,1,day,0,0,0,TimeSpan.Zero));
    [Fact] public void SearchAcrossFieldsAndSortWithoutMutatingSavedList()
    {
        var rows=new[]{A("Markets","BetaWire",2),A("Market update","AlphaWire",3),A("Weather","GammaWire",1)};
        Assert.Equal("Market update",Assert.Single(ReadLaterStore.Query(rows,"market alphawire",0)).Title);
        Assert.Equal(new[]{"Weather","Markets","Market update"},ReadLaterStore.Query(rows,"",1).Select(a=>a.Title));
        Assert.Equal(new[]{"Market update","Markets","Weather"},ReadLaterStore.Query(rows,"",2).Select(a=>a.Title));
        Assert.Equal("Markets",rows[0].Title);
    }
    [Fact] public void SourceAndSavedDateFiltersComposeWithSearchAndTitleSort()
    {
        var rows=new[]{A("Zeta","Wire",1),A("Beta","Wire",2),A("Alpha","wire",3),A("Other","Other Wire",3)};
        var since=new DateTimeOffset(2026,1,2,0,0,0,TimeSpan.Zero);
        Assert.Equal(new[]{"Alpha","Beta"},ReadLaterStore.Query(rows,"",3,"WIRE",since).Select(a=>a.Title));
        Assert.Equal("Alpha",Assert.Single(ReadLaterStore.Query(rows,"alpha",0,"Wire",since)).Title);
        Assert.Empty(ReadLaterStore.Query(rows,"",0,"Missing",since));
        Assert.Equal(4,rows.Length);
    }
    [Fact] public void ClipboardTextExcludesNonWebLinks()
    {
        var text=ReadLaterStore.CopyText(new[]{A("good","source",1),A("bad","source",2,"file:///C:/test")});
        Assert.Contains("https://example.org/",text);Assert.DoesNotContain("file:",text);Assert.DoesNotContain("bad",text);
    }

    [Fact] public void SavedIdentityPreservesCaseSensitivePathAndQueryAcrossReloadAndRemoval()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var path=Path.Combine(dir,"saved.json");
            var store=new ReadLaterStore(path);
            var upper=A("Upper","Wire",1,"https://example.org/A?q=X");
            var lower=A("Lower","Wire",2,"https://example.org/a?q=X");
            var query=A("Query","Wire",3,"https://example.org/A?q=x");
            var alias=upper with{Url="https://EXAMPLE.org/A?q=X#section"};
            Assert.Equal(new ReadLaterStore.ImportResult(3,1,0),store.MergeBackup(new[]{upper,lower,query,alias}));
            Assert.True(store.Contains(alias.Url));
            Assert.Equal(3,new ReadLaterStore(path).Items.Count);
            Assert.True(store.TryRemove(new[]{alias.Url}));
            Assert.False(store.Contains(upper.Url));Assert.True(store.Contains(lower.Url));Assert.True(store.Contains(query.Url));
            Assert.Equal(2,new ReadLaterStore(path).Items.Count);
        } finally {Directory.Delete(dir,true);}
    }

    [Fact] public void BackupRoundTripMergesWithoutOverwritingExistingAndPersists()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var first=new ReadLaterStore(Path.Combine(dir,"first.json"));
            first.MergeBackup(new[]{A("original","one",1,"https://example.org/a"),A("new","two",2,"https://example.org/b")});
            var backup=Path.Combine(dir,"backup.json");first.ExportBackup(backup);
            var secondPath=Path.Combine(dir,"second.json");
            var second=new ReadLaterStore(secondPath);
            second.MergeBackup(new[]{A("keep","existing",3,"https://example.org/a")});
            var result=second.MergeBackup(ReadLaterStore.ReadBackup(backup));
            Assert.Equal(new ReadLaterStore.ImportResult(1,1,0),result);
            Assert.Equal(new[]{"keep","new"},new ReadLaterStore(secondPath).Items.Select(a=>a.Title));
            Assert.Throws<InvalidDataException>(()=>second.MergeBackup(new[]{A("bad","",1,"file:///C:/test")}));
            Assert.Equal(2,second.Items.Count);
        } finally {Directory.Delete(dir,true);}
    }
 
    [Fact] public void SelectedBackupAndDetailedAddResultsPreserveLiveStore()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var path=Path.Combine(dir,"saved.json");
            var store=new ReadLaterStore(path);
            var first=new NewsItem("one","https://example.org/a","source",DateTimeOffset.Now);
            var second=new NewsItem("two","https://example.org/b","source",DateTimeOffset.Now);
            Assert.Equal(ReadLaterStore.AddResult.Added,store.AddDetailed(first));
            Assert.Equal(ReadLaterStore.AddResult.Duplicate,store.AddDetailed(first));
            Assert.Equal(ReadLaterStore.AddResult.Invalid,store.AddDetailed(first with {Url="file:///C:/test"}));
            Assert.Equal(ReadLaterStore.AddResult.Added,store.AddDetailed(second));
            var selected=Path.Combine(dir,"selected.json");
            store.ExportBackup(selected,store.Items.Where(x=>x.Url==first.Url).ToArray());
            Assert.Equal(first.Url,Assert.Single(ReadLaterStore.ReadBackup(selected)).Url);
            Assert.Equal(2,store.Items.Count);
            File.Delete(path);Directory.CreateDirectory(path);
            Assert.Equal(ReadLaterStore.AddResult.WriteFailed,store.AddDetailed(first with {Url="https://example.org/c"}));
            Assert.Equal(2,store.Items.Count);
        } finally {Directory.Delete(dir,true);}
    }

    [Fact] public void BookmarkExportEscapesMarkupAndPreservesLiveStore()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var path=Path.Combine(dir,"saved.json");var store=new ReadLaterStore(path);
            var article=A("<script>unsafe</script>","source",1,"https://example.org/?a=1&b=2");
            store.MergeBackup(new[]{article,A("unselected","source",2,"https://example.org/b")});
            var before=File.ReadAllText(path);var dest=Path.Combine(dir,"bookmarks.html");
            store.ExportBookmarks(dest,new[]{article});var html=File.ReadAllText(dest);
            Assert.Contains("NETSCAPE-Bookmark-file-1",html);Assert.Contains("&lt;script&gt;unsafe&lt;/script&gt;",html);
            Assert.Contains("a=1&amp;b=2",html);Assert.DoesNotContain("<script>",html);Assert.DoesNotContain("unselected",html);
            Assert.Throws<InvalidDataException>(()=>store.ExportBookmarks(path,new[]{article}));
            Assert.Throws<InvalidDataException>(()=>store.ExportBookmarks(dest,new[]{A("bad","source",1,"javascript:alert(1)")}));
            Assert.Equal(html,File.ReadAllText(dest));Assert.Equal(before,File.ReadAllText(path));Assert.Equal(2,store.Items.Count);
        } finally {Directory.Delete(dir,true);}
    }

    [Fact] public void RemovalCommitsBeforeNotificationAndPreservesMemoryOnWriteFailure()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var path=Path.Combine(dir,"saved.json");
            var store=new ReadLaterStore(path);
            store.MergeBackup(new[]{A("first","source",1,"https://example.org/a"),A("second","source",2,"https://example.org/b")});
            int events=0; store.Changed+=()=>events++;
            // A transient competing writer must not mutate memory or notify observers.
            using (var lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.False(store.TryRemove(new[]{"https://example.org/a"}));
                Assert.Equal(2,store.Items.Count);Assert.Equal(0,events);
            }
            // External deletion is a different conflict; never recreate a stale store silently.
            var original = File.ReadAllBytes(path);
            File.Delete(path);
            Assert.False(store.TryRemove(new[]{"https://example.org/a"}));
            Assert.Equal(2,store.Items.Count);Assert.Equal(0,events);
            Assert.False(File.Exists(path));
            File.WriteAllBytes(path, original);
            Assert.True(store.TryRemove(new[]{"https://example.org/a"}));
            Assert.Single(store.Items);Assert.Equal(1,events);
            Assert.Equal("second",Assert.Single(new ReadLaterStore(path).Items).Title);
        } finally {Directory.Delete(dir,true);}
    }

    [Fact] public void FullStorePreservesEveryExistingArticleAndFailedWritePreservesMemory()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var path=Path.Combine(dir,"saved.json");
            var store=new ReadLaterStore(path);
            store.MergeBackup(Enumerable.Range(0,299).Select(i=>A("saved","source",1,$"https://example.org/{i}")).ToArray());
            var result=store.MergeBackup(new[]{A("new","source",2,"https://example.org/new"),A("overflow","source",1,"https://example.org/overflow")});
            Assert.Equal(new ReadLaterStore.ImportResult(1,0,1),result);
            Assert.Equal(300,store.Items.Count);
            Assert.Contains(store.Items,a=>a.Url=="https://example.org/0");
            var failedPath=Path.Combine(dir,"blocked.json");var failed=new ReadLaterStore(failedPath);
            Directory.CreateDirectory(failedPath);
            var error=Record.Exception(()=>failed.MergeBackup(new[]{A("new","source",1)}));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.Empty(failed.Items);
        } finally {Directory.Delete(dir,true);}
    }
}
