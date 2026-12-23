namespace OpsisNewsCrawler.Core;

/// <summary>A cluster of headlines, not a claim that the facts are true or independently verified.</summary>
public sealed record StoryCluster(string Key, string Headline, DateTimeOffset LastUpdate,
    IReadOnlyList<NewsItem> Reports, int PublisherGroups)
{
    public string? ManualGroupId { get; init; }
}

public static class StoryExplorer
{
    public static IReadOnlyList<StoryCluster> Cluster(IEnumerable<NewsItem> news,
        TimeSpan? maxSeparation = null) => Cluster(news, maxSeparation, null);

    public static IReadOnlyList<StoryCluster> Cluster(IEnumerable<NewsItem> news,
        TimeSpan? maxSeparation, IReadOnlyDictionary<string, string>? assignments)
    {
        var window = TimeSpan.FromHours(Math.Clamp((maxSeparation ?? TimeSpan.FromHours(12)).TotalHours, 1, 72));
        var manual = StoryGrouping.Normalize(assignments);
        var groups = new List<List<NewsItem>>();
        var anchors = new List<HashSet<string>>();
        var manualIds = new List<string?>();
        var manualIndices = new Dictionary<string, int>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in news.Where(n => n.Kind == NewsItemKind.News && !string.IsNullOrWhiteSpace(n.Title))
                     .OrderByDescending(n => n.PublishedAt).Take(600))
        {
            var id = StoryGrouping.ReportId(item);
            if (!seen.Add(id)) continue;
            var words = HeadlineDedup.Words(item.Title);
            if (manual.TryGetValue(id, out var groupId))
            {
                if (manualIndices.TryGetValue(groupId, out var existing)) groups[existing].Add(item);
                else
                {
                    manualIndices[groupId] = groups.Count;
                    groups.Add(new List<NewsItem> { item });
                    anchors.Add(words);
                    manualIds.Add(groupId);
                }
                continue;
            }
            var index = -1;
            // Undated reports cannot establish a time-bounded automatic story.
            if (item.PublishedAt > DateTimeOffset.MinValue.AddYears(1))
                for (var i = 0; i < groups.Count; i++)
                {
                    if (manualIds[i] is not null || groups[i][0].PublishedAt <= DateTimeOffset.MinValue.AddYears(1)) continue;
                    if (groups[i][0].PublishedAt - item.PublishedAt > window) continue;
                    if (HeadlineDedup.AreSameStory(anchors[i], words)) { index = i; break; }
                }
            if (index < 0)
            {
                groups.Add(new List<NewsItem> { item });
                anchors.Add(words);
                manualIds.Add(null);
            }
            else groups[index].Add(item);
        }
        return groups.Select((g, index) =>
        {
            var first = g[0];
            var publishers = g.Select(BreakingEngine.Publisher).Select(PublisherIdentity.Canonical)
                .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            return new StoryCluster(first.Url, first.Title, g.Max(n => n.PublishedAt),
                g.OrderByDescending(n => n.PublishedAt).ToArray(), publishers) { ManualGroupId = manualIds[index] };
        }).OrderByDescending(g => g.LastUpdate).ToArray();
    }
}
